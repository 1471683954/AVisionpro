#include "FlowEditorWindow.h"
#include "FlowCanvasView.h"
#include "FlowNodeItem.h"
#include "FlowNodeSettingsDialog.h"
#include "FlowNodePaletteWidget.h"
#include "FlowNodeInfoPanel.h"
#include "FlowRunnerManager.h"
#include "FlowRunner.h"
#include "Widgets/WindowTitleBar.h"
#include "FlowConnectionItem.h"
#include "FlowScene.h"
#include "Settings/AppSettings.h"
#include "Settings/AppSettingsSignals.h"

#include <QAction>
#include <QCloseEvent>
#include <QFrame>
#include <QHBoxLayout>
#include <QInputDialog>
#include <QLabel>
#include <QLineEdit>
#include <QListWidget>
#include <QMenu>
#include <QMessageBox>
#include <QPushButton>
#include <QSettings>
#include <QShortcut>
#include <QSplitter>
#include <QStatusBar>
#include <QTimer>
#include <QToolBar>
#include <QVBoxLayout>
#include <QJsonArray>
#include <QJsonDocument>
#include <QJsonObject>
#include <QUuid>

FlowEditorWindow::FlowEditorWindow(bool readOnly, QWidget *parent)
    : QMainWindow(parent)
    , m_readOnly(readOnly)
    , m_switchingFlow(false)
    , m_currentFlowIndex(-1)
    , m_scene(new FlowScene(this))
    , m_view(new FlowCanvasView(this))
    , m_palette(nullptr)
    , m_infoPanel(nullptr)
    , m_flowList(nullptr)
    , m_zoomLabel(nullptr)
    , m_btnRunFlow(nullptr)
    , m_actSnapGrid(nullptr)
{
    setWindowTitle(QStringLiteral("视觉流程编辑"));
    resize(1280, 780);

    m_scene->setReadOnly(m_readOnly);
    m_view->setScene(m_scene);

    setupUi();
    setupToolBar();

    connect(m_scene, &FlowScene::nodeSettingsRequested, this, &FlowEditorWindow::onNodeSettings);
    connect(m_scene, &FlowScene::nodeRunRequested, this, &FlowEditorWindow::onRunNode);
    connect(m_scene, &FlowScene::nodeContextMenuRequested, this, &FlowEditorWindow::onNodeContextMenu);
    connect(m_scene, &FlowScene::connectionContextMenuRequested, this, &FlowEditorWindow::onConnectionContextMenu);
    connect(m_scene, &FlowScene::canvasContextMenuRequested, this, &FlowEditorWindow::onCanvasContextMenu);
    connect(m_scene, &FlowScene::connectionStarted, this, &FlowEditorWindow::onConnectionStarted);
    connect(m_scene, &FlowScene::connectionFinished, this, &FlowEditorWindow::onConnectionFinished);
    connect(m_view, &FlowCanvasView::nodeTypeDropped, this, [this](int nodeType, const QPointF &scenePos) {
        if (m_readOnly)
            return;
        m_scene->addNode(static_cast<FlowNodeType>(nodeType), scenePos);
    });
    connect(m_view, &FlowCanvasView::deleteSelectedRequested, this, [this]() {
        if (!m_readOnly)
            m_scene->deleteSelectedItems();
    });
    auto *deleteShortcut = new QShortcut(QKeySequence::Delete, this);
    deleteShortcut->setContext(Qt::WidgetWithChildrenShortcut);
    connect(deleteShortcut, &QShortcut::activated, this, [this]() {
        if (!m_readOnly && !m_scene->selectedItems().isEmpty())
            m_scene->deleteSelectedItems();
    });
    auto *backspaceShortcut = new QShortcut(QKeySequence(Qt::Key_Backspace), this);
    backspaceShortcut->setContext(Qt::WidgetWithChildrenShortcut);
    connect(backspaceShortcut, &QShortcut::activated, deleteShortcut, &QShortcut::activated);
    connect(m_view, &FlowCanvasView::zoomChanged, this, &FlowEditorWindow::onZoomChanged);

    connect(FlowRunnerManager::instance(), &FlowRunnerManager::nodeStarted, this,
            [this](const QString &flowId, const QString &nodeId, const QString &) {
        if (!isDisplayingFlow(flowId))
            return;
        FlowRunner *runner = FlowRunnerManager::instance()->runnerForFlow(flowId);
        QJsonObject inputs;
        if (runner) {
            QMetaObject::invokeMethod(runner, "nodeInputs", Qt::BlockingQueuedConnection,
                                      Q_RETURN_ARG(QJsonObject, inputs),
                                      Q_ARG(QString, nodeId));
        }
        if (FlowNodeItem *node = m_scene->nodeById(nodeId)) {
            node->setRunState(FlowNodeRunState::Running);
            if (!inputs.isEmpty())
                node->setRuntimeInputs(inputs);
        }
        if (m_infoPanel)
            m_infoPanel->refresh();
    });
    connect(FlowRunnerManager::instance(), &FlowRunnerManager::nodeFinished, this,
            [this](const QString &flowId, const QString &nodeId, bool success, qint64 durationMs) {
        if (!isDisplayingFlow(flowId))
            return;
        FlowRunner *runner = FlowRunnerManager::instance()->runnerForFlow(flowId);
        QJsonObject inputs;
        QJsonObject outputs;
        if (runner) {
            QMetaObject::invokeMethod(runner, "nodeInputs", Qt::BlockingQueuedConnection,
                                      Q_RETURN_ARG(QJsonObject, inputs),
                                      Q_ARG(QString, nodeId));
            if (success) {
                QMetaObject::invokeMethod(runner, "nodeOutputs", Qt::BlockingQueuedConnection,
                                          Q_RETURN_ARG(QJsonObject, outputs),
                                          Q_ARG(QString, nodeId));
            }
        }
        if (FlowNodeItem *node = m_scene->nodeById(nodeId)) {
            node->setExecutionDurationMs(durationMs);
            node->setRunState(success ? FlowNodeRunState::Success : FlowNodeRunState::Error);
            if (!inputs.isEmpty())
                node->setRuntimeInputs(inputs);
            if (success && !outputs.isEmpty())
                node->setRuntimeOutputs(outputs);
            else
                node->clearRuntimeOutputs();
        }
        if (m_infoPanel)
            m_infoPanel->refresh();
    });
    connect(FlowRunnerManager::instance(), &FlowRunnerManager::flowFinished, this, [this](const QString &, bool) {
        updateRunButtonsEnabled();
    });
    connect(AppSettingsSignals::instance(), &AppSettingsSignals::motorCurrentAngleChanged, this,
            [this](const QString &portId, double) {
                refreshMotorAngleNodes(portId);
            });
    connect(FlowRunnerManager::instance(), &FlowRunnerManager::flowStarted, this,
            [this](const QString &flowId, const QString &) {
        FlowRunner *runner = FlowRunnerManager::instance()->runnerForFlow(flowId);
        bool singleNodeMode = false;
        if (runner) {
            QMetaObject::invokeMethod(runner, "isSingleNodeMode", Qt::BlockingQueuedConnection,
                                      Q_RETURN_ARG(bool, singleNodeMode));
        }
        if (singleNodeMode) {
            updateRunButtonsEnabled();
            return;
        }
        if (!isDisplayingFlow(flowId)) {
            updateRunButtonsEnabled();
            return;
        }
        for (FlowNodeItem *node : m_scene->sortedNodesTopDown()) {
            node->setExecutionDurationMs(-1);
            node->clearRuntimePorts();
            node->setRunState(FlowNodeRunState::Idle);
        }
        updateRunButtonsEnabled();
    });
    connect(FlowRunnerManager::instance(), &FlowRunnerManager::logMessage, this, [this](const QString &message, const QString &) {
        statusBar()->showMessage(message, 3000);
    });

    loadAllFlows();
    if (m_flows.isEmpty()) {
        FlowDefinition def;
        def.id = QUuid::createUuid().toString(QUuid::WithoutBraces);
        def.name = QStringLiteral("默认流程");
        m_flows.append(def);
        saveAllFlows();
    }

    if (m_readOnly) {
        m_palette->setReadOnly(true);
        if (m_actSnapGrid)
            m_actSnapGrid->setEnabled(false);
    }

    QTimer::singleShot(0, this, &FlowEditorWindow::loadInitialFlow);

    statusBar()->showMessage(QStringLiteral("Shift 框选多模块 · Ctrl+点击追加选择 · Delete 删除选中"));

    installCustomTitleBar(this);
}

void FlowEditorWindow::loadInitialFlow()
{
    refreshFlowList();
    if (m_flows.isEmpty())
        return;

    m_switchingFlow = true;
    m_flowList->setCurrentRow(0);
    m_switchingFlow = false;

    if (m_currentFlowIndex < 0)
        switchToFlow(0);
}

void FlowEditorWindow::setupUi()
{
    auto *splitter = new QSplitter(Qt::Horizontal, this);

    auto *leftPanel = new QFrame(splitter);
    leftPanel->setObjectName(QStringLiteral("flowToolPanel"));
    leftPanel->setMinimumWidth(220);
    leftPanel->setMaximumWidth(280);
    auto *leftLayout = new QVBoxLayout(leftPanel);
    leftLayout->setContentsMargins(8, 8, 8, 8);
    leftLayout->setSpacing(8);

    auto *flowHeader = new QLabel(QStringLiteral("流程方案"), leftPanel);
    flowHeader->setObjectName(QStringLiteral("flowSectionTitle"));
    leftLayout->addWidget(flowHeader);

    m_flowList = new QListWidget(leftPanel);
    m_flowList->setObjectName(QStringLiteral("flowListWidget"));
    leftLayout->addWidget(m_flowList);

    auto *flowBtnRow = new QHBoxLayout;
    auto *btnAddFlow = new QPushButton(QStringLiteral("＋"), leftPanel);
    auto *btnDeleteFlow = new QPushButton(QStringLiteral("－"), leftPanel);
    auto *btnRenameFlow = new QPushButton(QStringLiteral("重命名"), leftPanel);
    btnAddFlow->setToolTip(QStringLiteral("添加流程"));
    btnDeleteFlow->setToolTip(QStringLiteral("删除流程"));
    btnRenameFlow->setToolTip(QStringLiteral("重命名流程"));
    btnAddFlow->setFixedWidth(36);
    btnDeleteFlow->setFixedWidth(36);
    flowBtnRow->addWidget(btnAddFlow);
    flowBtnRow->addWidget(btnDeleteFlow);
    flowBtnRow->addWidget(btnRenameFlow, 1);
    leftLayout->addLayout(flowBtnRow);

    m_palette = new FlowNodePaletteWidget(leftPanel);
    leftLayout->addWidget(m_palette, 1);

    connect(m_flowList, &QListWidget::currentRowChanged, this, &FlowEditorWindow::onFlowSelectionChanged);
    connect(btnAddFlow, &QPushButton::clicked, this, &FlowEditorWindow::onAddFlow);
    connect(btnDeleteFlow, &QPushButton::clicked, this, &FlowEditorWindow::onDeleteFlow);
    connect(btnRenameFlow, &QPushButton::clicked, this, &FlowEditorWindow::onRenameFlow);
    connect(m_palette, &FlowNodePaletteWidget::nodeActivated, this, &FlowEditorWindow::onPaletteNodeActivated);

    auto *canvasFrame = new QFrame(splitter);
    canvasFrame->setObjectName(QStringLiteral("flowCanvasFrame"));
    auto *canvasLayout = new QVBoxLayout(canvasFrame);
    canvasLayout->setContentsMargins(0, 0, 0, 0);
    canvasLayout->setSpacing(0);

    auto *canvasToolbar = new QFrame(canvasFrame);
    canvasToolbar->setObjectName(QStringLiteral("flowCanvasToolbar"));
    auto *canvasToolbarLayout = new QHBoxLayout(canvasToolbar);
    canvasToolbarLayout->setContentsMargins(10, 6, 10, 6);

    auto *canvasHint = new QLabel(QStringLiteral("画布：Shift 框选 · Ctrl+点多选 · Delete 删除"), canvasToolbar);
    canvasHint->setObjectName(QStringLiteral("flowCanvasHint"));
    canvasToolbarLayout->addWidget(canvasHint);
    canvasToolbarLayout->addStretch();

    m_zoomLabel = new QLabel(QStringLiteral("100%"), canvasToolbar);
    m_zoomLabel->setObjectName(QStringLiteral("flowZoomLabel"));
    m_zoomLabel->setMinimumWidth(48);
    m_zoomLabel->setAlignment(Qt::AlignCenter);
    canvasToolbarLayout->addWidget(m_zoomLabel);

    canvasLayout->addWidget(canvasToolbar);
    canvasLayout->addWidget(m_view, 1);

    splitter->addWidget(leftPanel);
    splitter->addWidget(canvasFrame);

    m_infoPanel = new FlowNodeInfoPanel(splitter);
    splitter->addWidget(m_infoPanel);

    splitter->setStretchFactor(0, 0);
    splitter->setStretchFactor(1, 1);
    splitter->setStretchFactor(2, 0);
    splitter->setSizes({240, 760, 260});

    connect(m_scene, &QGraphicsScene::selectionChanged, this, [this]() {
        if (m_infoPanel)
            m_infoPanel->updateFromScene(m_scene);
    });

    setCentralWidget(splitter);

    if (m_readOnly) {
        btnAddFlow->setEnabled(false);
        btnDeleteFlow->setEnabled(false);
        btnRenameFlow->setEnabled(false);
    }
}

void FlowEditorWindow::setupToolBar()
{
    auto *toolBar = addToolBar(QStringLiteral("流程工具"));
    toolBar->setObjectName(QStringLiteral("flowMainToolbar"));
    toolBar->setMovable(false);
    toolBar->setIconSize(QSize(18, 18));

    m_btnRunFlow = new QPushButton(QStringLiteral("▶  运行"), this);
    m_btnRunFlow->setObjectName(QStringLiteral("btnFlowRun"));
    connect(m_btnRunFlow, &QPushButton::clicked, this, &FlowEditorWindow::onRunFlow);
    toolBar->addWidget(m_btnRunFlow);

    toolBar->addSeparator();

    auto *btnSave = new QPushButton(QStringLiteral("保存"), this);
    btnSave->setObjectName(QStringLiteral("btnFlowSave"));
    btnSave->setShortcut(QKeySequence(QStringLiteral("Ctrl+S")));
    connect(btnSave, &QPushButton::clicked, this, &FlowEditorWindow::onSaveFlow);
    toolBar->addWidget(btnSave);

    toolBar->addSeparator();

    auto *actFit = new QAction(QStringLiteral("适应"), this);
    actFit->setToolTip(QStringLiteral("适应窗口显示全部节点"));
    connect(actFit, &QAction::triggered, m_view, &FlowCanvasView::fitContent);
    toolBar->addAction(actFit);

    auto *actZoomIn = new QAction(QStringLiteral("＋"), this);
    actZoomIn->setToolTip(QStringLiteral("放大"));
    connect(actZoomIn, &QAction::triggered, m_view, &FlowCanvasView::zoomIn);
    toolBar->addAction(actZoomIn);

    auto *actZoomOut = new QAction(QStringLiteral("－"), this);
    actZoomOut->setToolTip(QStringLiteral("缩小"));
    connect(actZoomOut, &QAction::triggered, m_view, &FlowCanvasView::zoomOut);
    toolBar->addAction(actZoomOut);

    auto *actResetZoom = new QAction(QStringLiteral("1:1"), this);
    actResetZoom->setToolTip(QStringLiteral("重置缩放"));
    connect(actResetZoom, &QAction::triggered, m_view, &FlowCanvasView::resetZoom);
    toolBar->addAction(actResetZoom);

    toolBar->addSeparator();

    m_actSnapGrid = new QAction(QStringLiteral("吸附网格"), this);
    m_actSnapGrid->setCheckable(true);
    m_actSnapGrid->setChecked(true);
    connect(m_actSnapGrid, &QAction::toggled, m_scene, &FlowScene::setSnapToGrid);
    toolBar->addAction(m_actSnapGrid);

    if (m_readOnly)
        m_btnRunFlow->setEnabled(false);
    updateRunButtonsEnabled();
}

void FlowEditorWindow::onZoomChanged(int percent)
{
    if (m_zoomLabel)
        m_zoomLabel->setText(QStringLiteral("%1%").arg(percent));
}

void FlowEditorWindow::onPaletteNodeActivated(int nodeType)
{
    if (m_readOnly)
        return;
    addNodeAtCenter(static_cast<FlowNodeType>(nodeType));
}

void FlowEditorWindow::addNodeAtCenter(FlowNodeType type)
{
    m_scene->addNode(type, m_view->viewportCenterScenePos());
}

void FlowEditorWindow::updateRunButtonsEnabled()
{
    const bool running = FlowRunnerManager::instance()->isFlowRunning(currentFlowId());
    if (m_btnRunFlow)
        m_btnRunFlow->setEnabled(!m_readOnly && !running);
    for (FlowNodeItem *node : m_scene->sortedNodesTopDown())
        node->setRunEnabled(!running);
}

void FlowEditorWindow::onRunFlow()
{
    const int row = m_flowList->currentRow();
    if (row < 0 || row >= m_flows.size()) {
        statusBar()->showMessage(QStringLiteral("请先在左侧流程方案中选择要运行的流程"), 3000);
        return;
    }
    if (FlowRunnerManager::instance()->isFlowRunning(currentFlowId())) {
        statusBar()->showMessage(QStringLiteral("流程正在运行"), 2000);
        return;
    }

    if (row != m_currentFlowIndex)
        switchToFlow(row);
    else
        storeCurrentFlowData();

    const FlowDefinition &def = m_flows.at(row);
    FlowRunnerManager::instance()->runFlowFromData(def.id, def.name, def.data, selectedStartNodeId());
}

QString FlowEditorWindow::currentFlowId() const
{
    if (m_currentFlowIndex < 0 || m_currentFlowIndex >= m_flows.size())
        return QString();
    return m_flows.at(m_currentFlowIndex).id;
}

bool FlowEditorWindow::isDisplayingFlow(const QString &flowId) const
{
    if (flowId.isEmpty())
        return true;
    return currentFlowId() == flowId;
}

QString FlowEditorWindow::selectedStartNodeId() const
{
    for (QGraphicsItem *item : m_scene->selectedItems()) {
        if (auto *node = dynamic_cast<FlowNodeItem *>(item))
            return node->nodeId();
    }
    return QString();
}

void FlowEditorWindow::refreshMotorAngleNodes(const QString &portId)
{
    for (FlowNodeItem *node : m_scene->sortedNodesTopDown()) {
        const FlowNodeType type = node->nodeType();
        if (type != FlowNodeType::ConvertAngle && type != FlowNodeType::HomeAngle)
            continue;
        if (!portId.isEmpty()
            && node->config().value(QStringLiteral("serialPortId")).toString() != portId) {
            continue;
        }
        node->update();
    }
    if (m_infoPanel)
        m_infoPanel->refresh();
}

void FlowEditorWindow::onRunNode(FlowNodeItem *node)
{
    if (!node)
        return;
    onRunNodeWithConfig(node, node->title(), node->config());
}

void FlowEditorWindow::onRunNodeWithConfig(FlowNodeItem *node, const QString &title, const QJsonObject &config)
{
    if (!node)
        return;
    if (FlowRunnerManager::instance()->isFlowRunning(currentFlowId())) {
        statusBar()->showMessage(QStringLiteral("流程正在运行"), 2000);
        return;
    }

    QHash<QString, QJsonObject> preserved;
    for (FlowNodeItem *other : m_scene->sortedNodesTopDown()) {
        if (other == node)
            continue;
        const QJsonObject outputs = other->runtimeOutputs();
        if (!outputs.isEmpty())
            preserved.insert(other->nodeId(), outputs);
    }

    FlowRunnerManager::instance()->runSingleNode(currentFlowId(), node->nodeId(), node->nodeType(), title, config,
                                                 m_scene->exportData(), preserved);
}

void FlowEditorWindow::onNodeContextMenu(FlowNodeItem *node, const QPoint &screenPos)
{
    if (!node)
        return;

    QMenu menu(this);
    QAction *actRun = menu.addAction(QStringLiteral("运行节点"));
    QAction *actToggleEnabled = menu.addAction(node->isModuleEnabled() ? QStringLiteral("禁用模块")
                                                                       : QStringLiteral("启用模块"));
    menu.addSeparator();
    QAction *actSettings = menu.addAction(QStringLiteral("参数设置"));
    QAction *actRename = menu.addAction(QStringLiteral("重命名"));
    QAction *actDelete = menu.addAction(QStringLiteral("删除节点"));
    menu.addSeparator();
    QAction *actConnect = menu.addAction(QStringLiteral("从此处连线"));

    if (m_readOnly || FlowRunnerManager::instance()->isFlowRunning(currentFlowId()))
        actRun->setEnabled(false);
    if (m_readOnly) {
        actSettings->setEnabled(false);
        actRename->setEnabled(false);
        actDelete->setEnabled(false);
        actConnect->setEnabled(false);
        actToggleEnabled->setEnabled(false);
    }

    QAction *chosen = menu.exec(screenPos);
    if (!chosen)
        return;
    if (chosen == actToggleEnabled) {
        node->setModuleEnabled(!node->isModuleEnabled());
        if (m_infoPanel)
            m_infoPanel->refresh();
        return;
    }

    if (chosen == actRun) {
        onRunNode(node);
    } else if (chosen == actSettings) {
        onNodeSettings(node);
    } else if (m_readOnly) {
        return;
    } else if (chosen == actRename) {
        onRenameNode(node);
    } else if (chosen == actDelete) {
        deleteNode(node);
    } else if (chosen == actConnect) {
        m_scene->startConnectionFrom(node);
    }
}

void FlowEditorWindow::onConnectionContextMenu(FlowConnectionItem *connection, const QPoint &screenPos)
{
    if (!connection)
        return;

    QMenu menu(this);
    QAction *actDelete = menu.addAction(QStringLiteral("删除连线"));
    if (m_readOnly)
        actDelete->setEnabled(false);

    QAction *chosen = menu.exec(screenPos);
    if (!chosen || m_readOnly || chosen != actDelete)
        return;

    m_scene->deleteConnection(connection);
    statusBar()->showMessage(QStringLiteral("连线已删除"), 2000);
}

void FlowEditorWindow::onCanvasContextMenu(const QPoint &screenPos)
{
    QMenu menu(this);
    const bool hasSelection = !m_scene->selectedItems().isEmpty();
    QAction *actFit = menu.addAction(QStringLiteral("适应窗口"));

    if (hasSelection)
        menu.addSeparator();
    QAction *actDeleteSelected = nullptr;
    if (hasSelection)
        actDeleteSelected = menu.addAction(QStringLiteral("删除选中"));
    if (hasSelection)
        menu.addSeparator();
    QAction *actClear = menu.addAction(QStringLiteral("清空流程"));
    if (m_readOnly) {
        if (actDeleteSelected)
            actDeleteSelected->setEnabled(false);
        actClear->setEnabled(false);
    }

    QAction *chosen = menu.exec(screenPos);
    if (!chosen)
        return;

    if (chosen == actFit) {
        m_view->fitContent();
        return;
    }
    if (m_readOnly)
        return;

    if (chosen == actDeleteSelected) {
        m_scene->deleteSelectedItems();
        statusBar()->showMessage(QStringLiteral("已删除选中项"), 2000);
    } else if (chosen == actClear) {
        clearCurrentFlow();
    }
}

void FlowEditorWindow::onConnectionStarted(FlowNodeItem *sourceNode)
{
    if (!sourceNode)
        return;
    statusBar()->showMessage(QStringLiteral("连线中：从「%1」拖到目标节点").arg(sourceNode->title()));
}

void FlowEditorWindow::onConnectionFinished(bool success, const QString &detail)
{
    if (!detail.isEmpty())
        statusBar()->showMessage(detail, 2000);
    else if (success)
        statusBar()->showMessage(QStringLiteral("连线已更新"), 2000);
}

void FlowEditorWindow::deleteNode(FlowNodeItem *node)
{
    if (m_readOnly || !node)
        return;
    m_scene->deleteNode(node);
}

void FlowEditorWindow::clearCurrentFlow()
{
    if (m_readOnly)
        return;
    const auto reply = QMessageBox::question(this, QStringLiteral("确认清空"),
                                             QStringLiteral("确定清空当前流程的所有节点吗？"));
    if (reply != QMessageBox::Yes)
        return;
    m_scene->clearFlow();
    if (m_infoPanel)
        m_infoPanel->updateFromScene(m_scene);
}

void FlowEditorWindow::loadAllFlows()
{
    m_flows.clear();
    QSettings settings;
    settings.beginGroup(QStringLiteral("FlowEditor"));

    const QByteArray flowsJson = settings.value(QStringLiteral("flows")).toByteArray();
    if (!flowsJson.isEmpty()) {
        const QJsonArray array = QJsonDocument::fromJson(flowsJson).array();
        for (const QJsonValue &value : array) {
            const QJsonObject obj = value.toObject();
            FlowDefinition def;
            def.id = obj.value(QStringLiteral("id")).toString();
            def.name = obj.value(QStringLiteral("name")).toString();
            def.data = obj.value(QStringLiteral("data")).toString().toUtf8();
            if (!def.id.isEmpty() && !def.name.isEmpty())
                m_flows.append(def);
        }
    } else {
        const QByteArray legacyData = settings.value(QStringLiteral("data")).toByteArray();
        if (!legacyData.isEmpty()) {
            FlowDefinition def;
            def.id = QUuid::createUuid().toString(QUuid::WithoutBraces);
            def.name = QStringLiteral("默认流程");
            def.data = legacyData;
            m_flows.append(def);
        }
    }

    settings.endGroup();
}

void FlowEditorWindow::saveAllFlows()
{
    if (m_currentFlowIndex >= 0 && m_currentFlowIndex < m_flows.size())
        m_flows[m_currentFlowIndex].data = m_scene->exportData();

    QJsonArray array;
    for (const FlowDefinition &def : m_flows) {
        QJsonObject obj;
        obj[QStringLiteral("id")] = def.id;
        obj[QStringLiteral("name")] = def.name;
        obj[QStringLiteral("data")] = QString::fromUtf8(def.data);
        array.append(obj);
    }

    QSettings settings;
    settings.beginGroup(QStringLiteral("FlowEditor"));
    settings.setValue(QStringLiteral("flows"), QString::fromUtf8(QJsonDocument(array).toJson(QJsonDocument::Compact)));
    settings.remove(QStringLiteral("data"));
    settings.endGroup();
}

void FlowEditorWindow::refreshFlowList()
{
    m_flowList->clear();
    for (const FlowDefinition &def : m_flows)
        m_flowList->addItem(def.name);
}

void FlowEditorWindow::storeCurrentFlowData()
{
    if (m_currentFlowIndex >= 0 && m_currentFlowIndex < m_flows.size())
        m_flows[m_currentFlowIndex].data = m_scene->exportData();
}

void FlowEditorWindow::switchToFlow(int index)
{
    if (index < 0 || index >= m_flows.size())
        return;

    m_switchingFlow = true;
    storeCurrentFlowData();
    m_currentFlowIndex = index;

    m_view->setUpdatesEnabled(false);
    m_scene->importData(m_flows.at(index).data);
    m_view->setUpdatesEnabled(true);

    m_switchingFlow = false;
    m_view->fitContent();
    m_view->viewport()->update();
    if (m_infoPanel) {
        m_infoPanel->setActiveFlowId(m_flows.at(index).id);
        m_infoPanel->updateFromScene(m_scene);
    }
    statusBar()->showMessage(QStringLiteral("已切换到：%1").arg(m_flows.at(index).name), 2000);
}

QString FlowEditorWindow::nextFlowName() const
{
    int n = 1;
    while (true) {
        const QString candidate = QStringLiteral("流程%1").arg(n);
        bool exists = false;
        for (const FlowDefinition &def : m_flows) {
            if (def.name == candidate) {
                exists = true;
                break;
            }
        }
        if (!exists)
            return candidate;
        ++n;
    }
}

void FlowEditorWindow::onFlowSelectionChanged()
{
    if (m_switchingFlow)
        return;
    const int row = m_flowList->currentRow();
    if (row == m_currentFlowIndex)
        return;
    switchToFlow(row);
}

void FlowEditorWindow::onAddFlow()
{
    if (m_readOnly)
        return;

    bool ok = false;
    const QString name = QInputDialog::getText(this, QStringLiteral("添加流程"),
                                                 QStringLiteral("流程名称："),
                                                 QLineEdit::Normal, nextFlowName(), &ok);
    if (!ok)
        return;

    const QString trimmed = name.trimmed();
    if (trimmed.isEmpty()) {
        QMessageBox::warning(this, QStringLiteral("添加失败"), QStringLiteral("流程名称不能为空"));
        return;
    }
    for (const FlowDefinition &def : m_flows) {
        if (def.name == trimmed) {
            QMessageBox::warning(this, QStringLiteral("添加失败"), QStringLiteral("流程名称已存在"));
            return;
        }
    }

    storeCurrentFlowData();

    FlowDefinition def;
    def.id = QUuid::createUuid().toString(QUuid::WithoutBraces);
    def.name = trimmed;
    m_flows.append(def);

    refreshFlowList();
    m_switchingFlow = true;
    m_flowList->setCurrentRow(m_flows.size() - 1);
    m_switchingFlow = false;
    switchToFlow(m_flows.size() - 1);
    saveAllFlows();
}

void FlowEditorWindow::onDeleteFlow()
{
    if (m_readOnly)
        return;
    if (m_flows.size() <= 1) {
        QMessageBox::warning(this, QStringLiteral("删除失败"), QStringLiteral("至少保留一个流程"));
        return;
    }

    const int row = m_flowList->currentRow();
    if (row < 0 || row >= m_flows.size())
        return;

    const auto reply = QMessageBox::question(this, QStringLiteral("确认删除"),
                                             QStringLiteral("确定删除流程「%1」吗？").arg(m_flows.at(row).name));
    if (reply != QMessageBox::Yes)
        return;

    m_flows.removeAt(row);
    refreshFlowList();

    const int newRow = qMin(row, m_flows.size() - 1);
    m_switchingFlow = true;
    m_flowList->setCurrentRow(newRow);
    m_switchingFlow = false;
    switchToFlow(newRow);
    saveAllFlows();
}

void FlowEditorWindow::onRenameFlow()
{
    if (m_readOnly)
        return;

    const int row = m_flowList->currentRow();
    if (row < 0 || row >= m_flows.size())
        return;

    bool ok = false;
    const QString name = QInputDialog::getText(this, QStringLiteral("重命名流程"),
                                                 QStringLiteral("流程名称："),
                                                 QLineEdit::Normal, m_flows.at(row).name, &ok);
    if (!ok)
        return;

    const QString trimmed = name.trimmed();
    if (trimmed.isEmpty()) {
        QMessageBox::warning(this, QStringLiteral("重命名失败"), QStringLiteral("流程名称不能为空"));
        return;
    }
    for (int i = 0; i < m_flows.size(); ++i) {
        if (i != row && m_flows.at(i).name == trimmed) {
            QMessageBox::warning(this, QStringLiteral("重命名失败"), QStringLiteral("流程名称已存在"));
            return;
        }
    }

    m_flows[row].name = trimmed;
    refreshFlowList();
    m_switchingFlow = true;
    m_flowList->setCurrentRow(row);
    m_switchingFlow = false;
    saveAllFlows();
}

void FlowEditorWindow::onRenameNode(FlowNodeItem *node)
{
    if (m_readOnly || !node)
        return;

    bool ok = false;
    const QString name = QInputDialog::getText(this, QStringLiteral("重命名节点"),
                                                 QStringLiteral("节点名称："),
                                                 QLineEdit::Normal, node->title(), &ok);
    if (!ok)
        return;

    const QString trimmed = name.trimmed();
    if (trimmed.isEmpty()) {
        QMessageBox::warning(this, QStringLiteral("重命名失败"), QStringLiteral("节点名称不能为空"));
        return;
    }

    node->setTitle(trimmed);
}

void FlowEditorWindow::onNodeSettings(FlowNodeItem *node)
{
    if (!node)
        return;

    FlowNodeSettingsDialog dialog(node->nodeType(), node->title(), node->config(), this, m_scene, node);
    const bool canRun = !m_readOnly && !FlowRunnerManager::instance()->isFlowRunning(currentFlowId());
    dialog.setRunEnabled(canRun);
    if (m_readOnly)
        dialog.setWindowTitle(dialog.windowTitle() + QStringLiteral(" (只读)"));

    connect(&dialog, &FlowNodeSettingsDialog::runRequested, this, [this, node, &dialog]() {
        node->setTitle(dialog.title());
        node->setConfig(dialog.config());
        onRunNodeWithConfig(node, dialog.title(), dialog.config());
    });

    if (dialog.exec() != QDialog::Accepted)
        return;
    if (m_readOnly)
        return;

    node->setTitle(dialog.title());
    node->setConfig(dialog.config());
    if (node->nodeType() == FlowNodeType::Branch) {
        dialog.applyBranchTargetSelections();
        const int rowCount = dialog.config().value(QStringLiteral("branches")).toArray().size();
        m_scene->trimBranchConnectionsToRowCount(node, rowCount);
    }
    if (m_infoPanel)
        m_infoPanel->refresh();
}

void FlowEditorWindow::onSaveFlow()
{
    if (m_readOnly)
        return;
    saveAllFlows();
    statusBar()->showMessage(QStringLiteral("流程已保存"), 3000);
}

void FlowEditorWindow::closeEvent(QCloseEvent *event)
{
    if (!m_readOnly)
        saveAllFlows();
    QMainWindow::closeEvent(event);
}
