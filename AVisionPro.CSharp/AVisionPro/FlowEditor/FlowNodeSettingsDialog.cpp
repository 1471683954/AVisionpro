#include "FlowNodeSettingsDialog.h"
#include "FlowInputBindingsPanel.h"
#include "FlowNodeConfigDefaults.h"
#include "FlowNodeInputBinding.h"
#include "FlowNodeItem.h"
#include "FlowScene.h"
#include "Settings/AppSettings.h"
#include "Settings/AppSettingsSignals.h"
#include "Settings/SerialPortEntry.h"
#include "Settings/PlcVariableEntry.h"
#include "Settings/VisionServerEntry.h"
#include "VisionClient/VisionClient.h"
#include "VisionClient/VisionClientManager.h"
#include "VisionClient/VisionVariableFetcher.h"

#include <QAbstractItemView>
#include <QApplication>
#include <QCheckBox>
#include <QComboBox>
#include <QDialogButtonBox>
#include <QDoubleSpinBox>
#include <QEventLoop>
#include <QFormLayout>
#include <QHBoxLayout>
#include <QHeaderView>
#include <QLabel>
#include <QLineEdit>
#include <QMessageBox>
#include <QPushButton>
#include <QSpinBox>
#include <QStackedWidget>
#include <QJsonArray>
#include <QSet>
#include <QSignalBlocker>
#include <QTimer>
#include <QTableWidget>
#include <QVBoxLayout>
#include <QFrame>
#include <QFileDialog>
#include <QDir>

namespace {

constexpr int kBranchRowHeight = 44;
constexpr int kBranchControlHeight = 32;
constexpr int kVisionVarTypeRole = Qt::UserRole + 1;

bool isMatReadVisionVarConfig(const QJsonObject &config)
{
    return VisionVariableFetcher::isMatLikeType(config.value(QStringLiteral("valueType")).toString());
}

QWidget *wrapTableCell(QWidget *parent, QWidget *widget, int hMargin = 6, int vMargin = 5)
{
    auto *container = new QWidget(parent);
    auto *layout = new QHBoxLayout(container);
    layout->setContentsMargins(hMargin, vMargin, hMargin, vMargin);
    layout->setSpacing(0);
    layout->addWidget(widget);
    return container;
}

void styleBranchTableWidget(QWidget *widget, int minWidth = 0)
{
    widget->setFixedHeight(kBranchControlHeight);
    widget->setSizePolicy(QSizePolicy::Expanding, QSizePolicy::Fixed);
    if (minWidth > 0)
        widget->setMinimumWidth(minWidth);
}

void styleBranchComboBox(QComboBox *combo)
{
    styleBranchTableWidget(combo, 120);
    combo->setSizeAdjustPolicy(QComboBox::AdjustToMinimumContentsLengthWithIcon);
    combo->setMinimumContentsLength(12);
    if (combo->view())
        combo->view()->setMinimumWidth(220);
}

void populateVisionServerCombo(QComboBox *combo)
{
    combo->clear();
    combo->addItem(QStringLiteral("（请选择）"), QString());
    for (const VisionServerEntry &server : AppSettings::instance()->visionServers())
        combo->addItem(server.displayText(), server.id);
}

void populateSerialPortCombo(QComboBox *combo)
{
    combo->clear();
    combo->addItem(QStringLiteral("（请选择）"), QString());
    for (const SerialPortEntry &entry : AppSettings::instance()->serialPorts())
        combo->addItem(entry.displayText(), entry.id);
}

void selectComboData(QComboBox *combo, const QString &data)
{
    const int index = combo->findData(data);
    combo->setCurrentIndex(index >= 0 ? index : 0);
}

QString branchTableStyleSheet()
{
    return QStringLiteral(
        "QTableWidget#branchConditionTable,"
        "QTableWidget#pathSegmentTable {"
        "  font-size: 12px;"
        "  border-radius: 4px;"
        "}"
        "QTableWidget#branchConditionTable::item,"
        "QTableWidget#pathSegmentTable::item {"
        "  padding: 0px;"
        "  border: none;"
        "}"
        "QTableWidget#branchConditionTable QHeaderView::section,"
        "QTableWidget#pathSegmentTable QHeaderView::section {"
        "  padding: 8px 10px;"
        "  font-size: 12px;"
        "}"
        "QTableWidget#branchConditionTable QLineEdit,"
        "QTableWidget#branchConditionTable QComboBox,"
        "QTableWidget#pathSegmentTable QLineEdit,"
        "QTableWidget#pathSegmentTable QComboBox {"
        "  min-height: 28px;"
        "  padding: 2px 8px;"
        "}"
        "QFrame#branchHintFrame {"
        "  background-color: #1a2430;"
        "  border: 1px solid #354656;"
        "  border-radius: 4px;"
        "  padding: 2px;"
        "}");
}

template<typename WidgetType>
WidgetType *branchCellWidget(QTableWidget *table, int row, int column)
{
    QWidget *cell = table->cellWidget(row, column);
    if (!cell)
        return nullptr;
    if (auto *direct = qobject_cast<WidgetType *>(cell))
        return direct;
    return cell->findChild<WidgetType *>();
}

int tableRowForWidget(QTableWidget *table, QWidget *widget)
{
    if (!table || !widget)
        return -1;

    for (int row = 0; row < table->rowCount(); ++row) {
        for (int col = 0; col < table->columnCount(); ++col) {
            QWidget *cell = table->cellWidget(row, col);
            if (!cell)
                continue;
            if (cell == widget || cell->isAncestorOf(widget))
                return row;
        }
    }
    return -1;
}

class TableRowSelectFilter : public QObject
{
public:
    explicit TableRowSelectFilter(QTableWidget *table, QObject *parent = nullptr)
        : QObject(parent)
        , m_table(table)
    {
    }

protected:
    bool eventFilter(QObject *watched, QEvent *event) override
    {
        if (!m_table || event->type() != QEvent::MouseButtonPress)
            return QObject::eventFilter(watched, event);

        auto *widget = qobject_cast<QWidget *>(watched);
        if (!widget)
            return QObject::eventFilter(watched, event);

        const int row = tableRowForWidget(m_table, widget);
        if (row >= 0)
            m_table->selectRow(row);
        return QObject::eventFilter(watched, event);
    }

private:
    QTableWidget *m_table;
};

void attachTableRowSelection(QTableWidget *table, QWidget *cellRoot)
{
    if (!table || !cellRoot)
        return;

    auto *filter = new TableRowSelectFilter(table, cellRoot);
    cellRoot->installEventFilter(filter);
    for (QWidget *child : cellRoot->findChildren<QWidget *>())
        child->installEventFilter(filter);
}

} // namespace

FlowNodeSettingsDialog::FlowNodeSettingsDialog(FlowNodeType type, const QString &title,
                                               const QJsonObject &config, QWidget *parent,
                                               FlowScene *scene, FlowNodeItem *node)
    : QDialog(parent)
    , m_type(type)
    , m_flowScene(scene)
    , m_flowNode(node)
    , m_btnRun(nullptr)
    , m_comboPlcVarRead(nullptr)
    , m_comboPlcVarWrite(nullptr)
    , m_editWriteValue(nullptr)
    , m_editVarName(nullptr)
    , m_comboVisionProcessServer(nullptr)
    , m_comboAlgorithm(nullptr)
    , m_spinDelay(nullptr)
    , m_branchTable(nullptr)
    , m_btnAddBranch(nullptr)
    , m_btnRemoveBranch(nullptr)
    , m_comboVisionServer(nullptr)
    , m_btnFetchMatVars(nullptr)
    , m_lblFetchStatus(nullptr)
    , m_comboMatVar(nullptr)
    , m_comboMatSourceNode(nullptr)
    , m_comboBoolSourceNode(nullptr)
    , m_lblMatSourceHint(nullptr)
    , m_comboVisionVar(nullptr)
    , m_comboVisionVarType(nullptr)
    , m_comboDisplayWindow(nullptr)
    , m_spinAngleInput(nullptr)
    , m_comboAngleSourceNode(nullptr)
    , m_comboSerialPort(nullptr)
    , m_spinMotorSpeed(nullptr)
    , m_lblMotorCurrentAngle(nullptr)
    , m_editSaveFolder(nullptr)
    , m_btnBrowseSaveFolder(nullptr)
    , m_pathSegmentTable(nullptr)
    , m_btnAddPathSegment(nullptr)
    , m_btnRemovePathSegment(nullptr)
    , m_inputBindingsPanel(nullptr)
    , m_refreshingBranchTargets(false)
{
    setWindowTitle(QStringLiteral("%1 - 节点设置").arg(flowNodeTypeName(type)));
    setModal(true);
    if (type == FlowNodeType::Branch) {
        resize(980, 560);
        setMinimumSize(900, 480);
    } else if (type == FlowNodeType::SaveImage) {
        resize(720, 620);
        setMinimumSize(640, 520);
    } else if (type == FlowNodeType::ConvertAngle || type == FlowNodeType::HomeAngle) {
        resize(480, 420);
    } else {
        resize(460, 320);
    }

    m_editTitle = new QLineEdit(title, this);
    m_chkModuleEnabled = new QCheckBox(QStringLiteral("启用此模块（禁用时流程运行将跳过）"), this);
    m_chkModuleEnabled->setChecked(true);
    m_stack = new QStackedWidget(this);
    m_stack->addWidget(buildPage(type));

    auto *buttonBox = new QDialogButtonBox(this);
    m_btnRun = buttonBox->addButton(QStringLiteral("运行"), QDialogButtonBox::ActionRole);
    buttonBox->addButton(QDialogButtonBox::Ok);
    buttonBox->addButton(QDialogButtonBox::Cancel);
    connect(m_btnRun, &QPushButton::clicked, this, &FlowNodeSettingsDialog::onRunClicked);
    connect(buttonBox, &QDialogButtonBox::accepted, this, [this]() {
        QString errorMessage;
        if (!validateInputs(&errorMessage)) {
            QMessageBox::warning(this, QStringLiteral("参数错误"), errorMessage);
            return;
        }
        accept();
    });
    connect(buttonBox, &QDialogButtonBox::rejected, this, &QDialog::reject);

    auto *mainLayout = new QVBoxLayout(this);
    mainLayout->setContentsMargins(16, 16, 16, 16);
    mainLayout->setSpacing(12);
    mainLayout->addWidget(m_chkModuleEnabled);

    if (type == FlowNodeType::Branch || type == FlowNodeType::SaveImage) {
        mainLayout->setContentsMargins(20, 18, 20, 18);
        mainLayout->setSpacing(14);

        auto *titleRow = new QHBoxLayout;
        titleRow->setSpacing(10);
        auto *titleLabel = new QLabel(QStringLiteral("节点名称"), this);
        titleLabel->setFixedWidth(68);
        titleLabel->setStyleSheet(QStringLiteral("color: #b8c9d9; font-size: 12px;"));
        titleRow->addWidget(titleLabel);
        titleRow->addWidget(m_editTitle, 1);
        mainLayout->addLayout(titleRow);
        m_stack->setSizePolicy(QSizePolicy::Expanding, QSizePolicy::Expanding);
        mainLayout->addWidget(m_stack, 1);
    } else {
        auto *formLayout = new QFormLayout;
        formLayout->addRow(QStringLiteral("节点名称:"), m_editTitle);
        formLayout->addRow(QStringLiteral("参数:"), m_stack);
        mainLayout->addLayout(formLayout);
    }
    mainLayout->addWidget(buttonBox);

    QJsonObject merged = defaultConfigForNodeType(type);
    for (auto it = config.constBegin(); it != config.constEnd(); ++it)
        merged[it.key()] = it.value();
    applyMergedConfig(merged);

    if (m_inputBindingsPanel)
        m_inputBindingsPanel->loadFromConfig(merged);

    if (type == FlowNodeType::ConvertAngle || type == FlowNodeType::HomeAngle) {
        connect(AppSettingsSignals::instance(), &AppSettingsSignals::motorCurrentAngleChanged, this,
                [this](const QString &portId, double) {
                    if (m_comboSerialPort && m_comboSerialPort->currentData().toString() == portId)
                        refreshMotorCurrentAngleLabel();
                });
    }
}

QComboBox *FlowNodeSettingsDialog::createOperatorCombo(QWidget *parent) const
{
    auto *combo = new QComboBox(parent);
    combo->addItems({QStringLiteral("=="), QStringLiteral("!="),
                     QStringLiteral(">"), QStringLiteral("<")});
    return combo;
}

QComboBox *FlowNodeSettingsDialog::createPlcReadSourceCombo(QWidget *parent,
                                                              const QString &selectedId) const
{
    auto *combo = new QComboBox(parent);
    combo->setSizePolicy(QSizePolicy::Expanding, QSizePolicy::Fixed);
    combo->setMinimumWidth(180);
    combo->addItem(QStringLiteral("（请选择读 PLC）"), QString());

    if (m_flowScene) {
        for (FlowNodeItem *node : m_flowScene->sortedNodesTopDown()) {
            if (node->nodeType() != FlowNodeType::ReadPlc || node == m_flowNode)
                continue;
            const QString label = QStringLiteral("读 PLC · %1").arg(node->title());
            combo->addItem(label, node->nodeId());
        }
    }

    const int index = combo->findData(selectedId);
    if (index >= 0)
        combo->setCurrentIndex(index);
    return combo;
}

QComboBox *FlowNodeSettingsDialog::createBranchSourceCombo(QWidget *parent,
                                                             const QString &selectedId) const
{
    auto *combo = new QComboBox(parent);
    combo->setSizePolicy(QSizePolicy::Expanding, QSizePolicy::Fixed);
    combo->setMinimumWidth(180);
    combo->addItem(QStringLiteral("（请选择输入源）"), QString());

    if (m_flowScene) {
        for (FlowNodeItem *node : m_flowScene->sortedNodesTopDown()) {
            if (node == m_flowNode)
                continue;
            if (node->nodeType() == FlowNodeType::ReadPlc) {
                const QString label = QStringLiteral("读 PLC · %1").arg(node->title());
                combo->addItem(label, node->nodeId());
                continue;
            }
            if (node->nodeType() == FlowNodeType::ReadVisionVar
                && !isMatReadVisionVarConfig(node->config())) {
                const QString varName = node->config().value(QStringLiteral("varName")).toString();
                const QString typeText = node->config().value(QStringLiteral("valueType")).toString();
                QString label = QStringLiteral("读视觉变量 · %1").arg(node->title());
                if (!varName.isEmpty())
                    label += QStringLiteral(" (%1)").arg(varName);
                if (typeText == QStringLiteral("bool"))
                    label += QStringLiteral(" [bool]");
                combo->addItem(label, node->nodeId());
            }
        }
    }

    const int index = combo->findData(selectedId);
    if (index >= 0)
        combo->setCurrentIndex(index);
    return combo;
}

QComboBox *FlowNodeSettingsDialog::createBoolSourceCombo(QWidget *parent,
                                                         const QString &selectedId) const
{
    auto *combo = new QComboBox(parent);
    combo->setSizePolicy(QSizePolicy::Expanding, QSizePolicy::Fixed);
    combo->setMinimumWidth(180);
    combo->addItem(QStringLiteral("（不显示 OK/NG）"), QString());

    const QSet<QString> upstreamIds = upstreamVisionVarSourceNodeIds();
    QSet<QString> added;

    auto appendVisionVarNode = [&](FlowNodeItem *node, bool markUpstream) {
        if (!node || added.contains(node->nodeId()))
            return;
        if (node->nodeType() != FlowNodeType::ReadVisionVar || isMatReadVisionVarConfig(node->config()))
            return;

        added.insert(node->nodeId());
        const QString varName = node->config().value(QStringLiteral("varName")).toString();
        const QString typeText = node->config().value(QStringLiteral("valueType")).toString();
        QString label = QStringLiteral("读视觉变量 · %1").arg(node->title());
        if (!varName.isEmpty())
            label += QStringLiteral(" (%1)").arg(varName);
        if (!typeText.isEmpty())
            label += QStringLiteral(" [%1]").arg(typeText);
        if (markUpstream)
            label += QStringLiteral(" ↑");
        combo->addItem(label, node->nodeId());
    };

    if (m_flowScene) {
        for (FlowNodeItem *node : m_flowScene->sortedNodesTopDown()) {
            if (node == m_flowNode)
                continue;
            if (!upstreamIds.contains(node->nodeId()))
                continue;
            appendVisionVarNode(node, true);
        }

        for (FlowNodeItem *node : m_flowScene->sortedNodesTopDown()) {
            if (node == m_flowNode)
                continue;
            appendVisionVarNode(node, false);
        }

        if (!selectedId.isEmpty() && !added.contains(selectedId)) {
            if (FlowNodeItem *savedNode = m_flowScene->nodeById(selectedId))
                appendVisionVarNode(savedNode, false);
        }
    }

    const int index = combo->findData(selectedId);
    if (index >= 0)
        combo->setCurrentIndex(index);
    return combo;
}

QSet<QString> FlowNodeSettingsDialog::upstreamVisionVarSourceNodeIds() const
{
    QSet<QString> result;
    if (!m_flowScene || !m_flowNode)
        return result;

    QSet<QString> visited;
    QVector<FlowNodeItem *> queue = m_flowScene->predecessorNodes(m_flowNode);
    while (!queue.isEmpty()) {
        FlowNodeItem *node = queue.takeFirst();
        if (!node || visited.contains(node->nodeId()))
            continue;
        visited.insert(node->nodeId());

        if (node->nodeType() == FlowNodeType::ReadVisionVar
            && !isMatReadVisionVarConfig(node->config())) {
            result.insert(node->nodeId());
        }

        for (FlowNodeItem *pred : m_flowScene->predecessorNodes(node)) {
            if (!visited.contains(pred->nodeId()))
                queue.append(pred);
        }
    }
    return result;
}

QComboBox *FlowNodeSettingsDialog::createOutputSourceCombo(QWidget *parent,
                                                           const QString &selectedId) const
{
    auto *combo = new QComboBox(parent);
    combo->setSizePolicy(QSizePolicy::Expanding, QSizePolicy::Fixed);
    combo->setMinimumWidth(180);
    combo->addItem(QStringLiteral("（请选择上游节点）"), QString());

    QSet<QString> predecessorIds;
    if (m_flowScene && m_flowNode) {
        QSet<QString> visited;
        QVector<FlowNodeItem *> queue = m_flowScene->predecessorNodes(m_flowNode);
        while (!queue.isEmpty()) {
            FlowNodeItem *node = queue.takeFirst();
            if (!node || visited.contains(node->nodeId()))
                continue;
            visited.insert(node->nodeId());
            if (flowNodeProducesOutput(node->nodeType()))
                predecessorIds.insert(node->nodeId());
            for (FlowNodeItem *pred : m_flowScene->predecessorNodes(node)) {
                if (!visited.contains(pred->nodeId()))
                    queue.append(pred);
            }
        }
    }

    if (m_flowScene) {
        for (FlowNodeItem *node : m_flowScene->sortedNodesTopDown()) {
            if (node == m_flowNode || !predecessorIds.contains(node->nodeId()))
                continue;
            const QString label = QStringLiteral("%1 · %2")
                                      .arg(flowNodeTypeName(node->nodeType()), node->title());
            combo->addItem(label, node->nodeId());
        }

        if (!selectedId.isEmpty() && !predecessorIds.contains(selectedId)) {
            if (FlowNodeItem *savedNode = m_flowScene->nodeById(selectedId)) {
                const QString label = QStringLiteral("%1 · %2 (已断开)")
                                          .arg(flowNodeTypeName(savedNode->nodeType()), savedNode->title());
                combo->addItem(label, selectedId);
            }
        }
    }

    const int index = combo->findData(selectedId);
    if (index >= 0)
        combo->setCurrentIndex(index);
    return combo;
}

QSet<QString> FlowNodeSettingsDialog::upstreamMatSourceNodeIds() const
{
    QSet<QString> result;
    if (!m_flowScene || !m_flowNode)
        return result;

    QSet<QString> visited;
    QVector<FlowNodeItem *> queue = m_flowScene->predecessorNodes(m_flowNode);
    while (!queue.isEmpty()) {
        FlowNodeItem *node = queue.takeFirst();
        if (!node || visited.contains(node->nodeId()))
            continue;
        visited.insert(node->nodeId());

        const FlowNodeType nodeType = node->nodeType();
        if (nodeType == FlowNodeType::ReadVisionVar && isMatReadVisionVarConfig(node->config()))
            result.insert(node->nodeId());

        for (FlowNodeItem *pred : m_flowScene->predecessorNodes(node)) {
            if (!visited.contains(pred->nodeId()))
                queue.append(pred);
        }
    }
    return result;
}

QComboBox *FlowNodeSettingsDialog::createMatSourceCombo(QWidget *parent,
                                                        const QString &selectedId) const
{
    auto *combo = new QComboBox(parent);
    combo->setSizePolicy(QSizePolicy::Expanding, QSizePolicy::Fixed);
    combo->setMinimumWidth(260);
    combo->addItem(QStringLiteral("（请选择 mat 来源）"), QString());

    const QSet<QString> upstreamIds = upstreamMatSourceNodeIds();
    if (m_flowScene) {
        for (FlowNodeItem *node : m_flowScene->sortedNodesTopDown()) {
            if (!upstreamIds.contains(node->nodeId()))
                continue;
            const QJsonObject cfg = node->config();
            const QString varName = cfg.value(QStringLiteral("varName")).toString();
            QString label = QStringLiteral("%1 · %2").arg(flowNodeTypeName(node->nodeType()), node->title());
            if (!varName.isEmpty())
                label += QStringLiteral("（%1）").arg(varName);
            combo->addItem(label, node->nodeId());
        }
    }

    const int index = combo->findData(selectedId);
    if (index >= 0)
        combo->setCurrentIndex(index);
    return combo;
}

void FlowNodeSettingsDialog::refreshMatSourceHint()
{
    if (!m_lblMatSourceHint)
        return;

    if (!m_comboMatSourceNode) {
        m_lblMatSourceHint->clear();
        return;
    }

    const QString selectedId = m_comboMatSourceNode->currentData().toString();
    if (selectedId.isEmpty()) {
        const QSet<QString> upstreamIds = upstreamMatSourceNodeIds();
        if (upstreamIds.isEmpty()) {
            m_lblMatSourceHint->setText(
                QStringLiteral("上游无 mat 类型的读视觉变量节点，请先连接并配置"));
        } else {
            m_lblMatSourceHint->setText(
                QStringLiteral("上游有 %1 个 mat 读视觉变量，请手动选择来源")
                    .arg(upstreamIds.size()));
        }
        return;
    }

    if (!m_flowScene) {
        m_lblMatSourceHint->clear();
        return;
    }

    FlowNodeItem *sourceNode = m_flowScene->nodeById(selectedId);
    if (!sourceNode) {
        m_lblMatSourceHint->setText(QStringLiteral("指定节点已不存在"));
        return;
    }

    const QJsonObject cfg = sourceNode->config();
    const QString varName = cfg.value(QStringLiteral("varName")).toString();
    const QString valueType = cfg.value(QStringLiteral("valueType")).toString();
    const QString varText = varName.isEmpty() ? QStringLiteral("未配置变量") : varName;
    const QString typeText = valueType.isEmpty() ? QStringLiteral("mat") : valueType;
    m_lblMatSourceHint->setText(
        QStringLiteral("mat 来自 %1 · %2（变量 %3，类型 %4）")
            .arg(flowNodeTypeName(sourceNode->nodeType()), sourceNode->title(), varText, typeText));
}

QComboBox *FlowNodeSettingsDialog::createPlcVariableCombo(QWidget *parent,
                                                          const QString &selectedId) const
{
    auto *combo = new QComboBox(parent);
    combo->setSizePolicy(QSizePolicy::Expanding, QSizePolicy::Fixed);
    combo->setMinimumWidth(180);
    combo->addItem(QStringLiteral("（请选择 PLC 变量）"), QString());

    for (const PlcVariableEntry &entry : AppSettings::instance()->plcVariables())
        combo->addItem(entry.name, entry.id);

    const int index = combo->findData(selectedId);
    if (index >= 0)
        combo->setCurrentIndex(index);
    return combo;
}

void FlowNodeSettingsDialog::configureBranchTable()
{
    if (!m_branchTable)
        return;

    m_branchTable->setColumnCount(6);
    m_branchTable->setHorizontalHeaderLabels({
        QStringLiteral("序号"),
        QStringLiteral("名称"),
        QStringLiteral("输入源"),
        QStringLiteral("运算符"),
        QStringLiteral("比较值"),
        QStringLiteral("执行分支"),
    });
    m_branchTable->setSelectionBehavior(QAbstractItemView::SelectRows);
    m_branchTable->setSelectionMode(QAbstractItemView::SingleSelection);
    m_branchTable->setAlternatingRowColors(true);
    m_branchTable->setShowGrid(false);
    m_branchTable->setWordWrap(false);
    m_branchTable->setHorizontalScrollMode(QAbstractItemView::ScrollPerPixel);
    m_branchTable->setSizePolicy(QSizePolicy::Expanding, QSizePolicy::Expanding);
    m_branchTable->setMinimumHeight(240);
    m_branchTable->verticalHeader()->setVisible(false);
    m_branchTable->verticalHeader()->setDefaultSectionSize(kBranchRowHeight);
    m_branchTable->setObjectName(QStringLiteral("branchConditionTable"));

    QHeaderView *header = m_branchTable->horizontalHeader();
    header->setStretchLastSection(true);
    header->setDefaultAlignment(Qt::AlignLeft | Qt::AlignVCenter);
    header->setMinimumSectionSize(48);
    header->setHighlightSections(false);
    header->setFixedHeight(36);
    header->setSectionResizeMode(0, QHeaderView::Fixed);
    header->setSectionResizeMode(1, QHeaderView::Fixed);
    header->setSectionResizeMode(2, QHeaderView::Stretch);
    header->setSectionResizeMode(3, QHeaderView::Fixed);
    header->setSectionResizeMode(4, QHeaderView::Fixed);
    header->setSectionResizeMode(5, QHeaderView::Stretch);
    m_branchTable->setColumnWidth(0, 52);
    m_branchTable->setColumnWidth(1, 100);
    m_branchTable->setColumnWidth(3, 60);
    m_branchTable->setColumnWidth(4, 80);
    m_branchTable->setColumnWidth(5, 180);
}

void FlowNodeSettingsDialog::refreshBranchRowIndices()
{
    if (!m_branchTable)
        return;

    QFont indexFont = m_branchTable->font();
    indexFont.setBold(true);

    for (int row = 0; row < m_branchTable->rowCount(); ++row) {
        auto *indexItem = m_branchTable->item(row, 0);
        if (!indexItem) {
            indexItem = new QTableWidgetItem();
            indexItem->setFlags(Qt::ItemIsEnabled);
            indexItem->setTextAlignment(Qt::AlignCenter);
            indexItem->setFont(indexFont);
            indexItem->setForeground(QColor(QStringLiteral("#ffd060")));
            m_branchTable->setItem(row, 0, indexItem);
        }
        indexItem->setText(branchIndexMark(row));
        indexItem->setToolTip(QStringLiteral("与连线上数字 %1 对应").arg(branchIndexMark(row)));
    }
    refreshBranchTargets();
}

void FlowNodeSettingsDialog::refreshBranchTargets()
{
    if (!m_branchTable)
        return;

    QVector<FlowNodeItem *> branchChildren;
    if (m_flowScene && m_flowNode) {
        for (const FlowNodeLink &link : m_flowScene->outgoingLinks(m_flowNode)) {
            if (link.branchIndex < 0 || !link.node)
                continue;
            if (!branchChildren.contains(link.node))
                branchChildren.append(link.node);
        }
    }

    m_refreshingBranchTargets = true;
    for (int row = 0; row < m_branchTable->rowCount(); ++row) {
        auto *targetCombo = branchCellWidget<QComboBox>(m_branchTable, row, 5);
        if (!targetCombo)
            continue;

        QString selectedId;
        if (m_flowScene && m_flowNode) {
            for (const FlowNodeLink &link : m_flowScene->outgoingLinks(m_flowNode)) {
                if (link.branchIndex == row && link.node) {
                    selectedId = link.node->nodeId();
                    break;
                }
            }
        }

        QSignalBlocker blocker(targetCombo);
        targetCombo->clear();
        targetCombo->addItem(QStringLiteral("（未选择）"), QString());
        for (FlowNodeItem *child : branchChildren)
            targetCombo->addItem(QStringLiteral("→ %1").arg(child->title()), child->nodeId());

        const int index = targetCombo->findData(selectedId);
        targetCombo->setCurrentIndex(index >= 0 ? index : 0);
        if (branchChildren.isEmpty()) {
            targetCombo->setToolTip(QStringLiteral("请先在画布从分支节点拖连线 %1 到子节点")
                                      .arg(branchIndexMark(row)));
        } else {
            targetCombo->setToolTip(QStringLiteral("选择连线 %1 的子节点（仅显示本分支已连接的下游节点）")
                                      .arg(branchIndexMark(row)));
        }
    }
    m_refreshingBranchTargets = false;
}

void FlowNodeSettingsDialog::applyBranchTargetSelections()
{
    if (!m_flowScene || !m_flowNode || !m_branchTable)
        return;

    for (int row = 0; row < m_branchTable->rowCount(); ++row) {
        auto *targetCombo = branchCellWidget<QComboBox>(m_branchTable, row, 5);
        if (!targetCombo)
            continue;

        const QString targetId = targetCombo->currentData().toString();
        FlowNodeItem *targetNode = targetId.isEmpty() ? nullptr : m_flowScene->nodeById(targetId);
        m_flowScene->setBranchConnectionAt(m_flowNode, row, targetNode);
    }
}

void FlowNodeSettingsDialog::addBranchRow(const QJsonObject &entry)
{
    if (!m_branchTable)
        return;

    const int row = m_branchTable->rowCount();
    m_branchTable->insertRow(row);
    m_branchTable->setRowHeight(row, kBranchRowHeight);

    auto *nameEdit = new QLineEdit(entry.value(QStringLiteral("name")).toString(
                                       QStringLiteral("分支%1").arg(row + 1)), m_branchTable);
    styleBranchTableWidget(nameEdit, 80);
    m_branchTable->setCellWidget(row, 1, wrapTableCell(m_branchTable, nameEdit));

    auto *sourceCombo = createBranchSourceCombo(
        m_branchTable, entry.value(QStringLiteral("sourceNodeId")).toString());
    styleBranchComboBox(sourceCombo);
    m_branchTable->setCellWidget(row, 2, wrapTableCell(m_branchTable, sourceCombo));

    auto *operatorCombo = createOperatorCombo(m_branchTable);
    styleBranchComboBox(operatorCombo);
    operatorCombo->setMinimumWidth(52);
    const int operatorIndex = operatorCombo->findText(entry.value(QStringLiteral("operator")).toString(
                                                          QStringLiteral("==")));
    if (operatorIndex >= 0)
        operatorCombo->setCurrentIndex(operatorIndex);
    m_branchTable->setCellWidget(row, 3, wrapTableCell(m_branchTable, operatorCombo, 4, 5));

    auto *valueEdit = new QLineEdit(entry.value(QStringLiteral("compareValue")).toString(
                                        QStringLiteral("1")), m_branchTable);
    styleBranchTableWidget(valueEdit, 56);
    valueEdit->setAlignment(Qt::AlignCenter);
    m_branchTable->setCellWidget(row, 4, wrapTableCell(m_branchTable, valueEdit, 4, 5));

    auto *targetCombo = new QComboBox(m_branchTable);
    styleBranchComboBox(targetCombo);
    m_branchTable->setCellWidget(row, 5, wrapTableCell(m_branchTable, targetCombo));

    refreshBranchRowIndices();
}

void FlowNodeSettingsDialog::populateBranchTable(const QJsonArray &branches,
                                                 const QString &legacySourceNodeId)
{
    if (!m_branchTable)
        return;

    m_branchTable->setRowCount(0);
    if (branches.isEmpty()) {
        addBranchRow(defaultBranchEntry(QStringLiteral("分支1")));
        return;
    }

    for (const QJsonValue &value : branches) {
        QJsonObject entry = value.toObject();
        if (!entry.contains(QStringLiteral("sourceNodeId")) && !legacySourceNodeId.isEmpty())
            entry[QStringLiteral("sourceNodeId")] = legacySourceNodeId;
        addBranchRow(entry);
    }
}

QJsonArray FlowNodeSettingsDialog::branchTableToJson() const
{
    QJsonArray branches;
    if (!m_branchTable)
        return branches;

    for (int row = 0; row < m_branchTable->rowCount(); ++row) {
        QJsonObject entry;
        if (auto *nameEdit = branchCellWidget<QLineEdit>(m_branchTable, row, 1))
            entry[QStringLiteral("name")] = nameEdit->text().trimmed();
        if (auto *sourceCombo = branchCellWidget<QComboBox>(m_branchTable, row, 2))
            entry[QStringLiteral("sourceNodeId")] = sourceCombo->currentData().toString();
        if (auto *operatorCombo = branchCellWidget<QComboBox>(m_branchTable, row, 3))
            entry[QStringLiteral("operator")] = operatorCombo->currentText();
        if (auto *valueEdit = branchCellWidget<QLineEdit>(m_branchTable, row, 4))
            entry[QStringLiteral("compareValue")] = valueEdit->text().trimmed();
        branches.append(entry);
    }
    return branches;
}

void FlowNodeSettingsDialog::applyMergedConfig(const QJsonObject &merged)
{
    if (m_chkModuleEnabled)
        m_chkModuleEnabled->setChecked(merged.value(QStringLiteral("enabled")).toBool(true));
    if (m_comboPlcVarRead) {
        const int index = m_comboPlcVarRead->findData(merged.value(QStringLiteral("variableId")).toString());
        if (index >= 0)
            m_comboPlcVarRead->setCurrentIndex(index);
    }
    if (m_comboPlcVarWrite) {
        const int index = m_comboPlcVarWrite->findData(merged.value(QStringLiteral("variableId")).toString());
        if (index >= 0)
            m_comboPlcVarWrite->setCurrentIndex(index);
    }
    if (m_editVarName)
        m_editVarName->setText(merged.value(QStringLiteral("varName")).toString(QStringLiteral("image")));
    if (m_comboVisionProcessServer)
        selectComboData(m_comboVisionProcessServer, merged.value(QStringLiteral("serverId")).toString());

    if (m_comboVisionServer)
        selectComboData(m_comboVisionServer, merged.value(QStringLiteral("serverId")).toString());
    if (m_comboDisplayWindow) {
        const int windowIndex = merged.value(QStringLiteral("windowIndex")).toInt(0);
        const int index = m_comboDisplayWindow->findData(windowIndex);
        if (index >= 0)
            m_comboDisplayWindow->setCurrentIndex(index);
    }
    if (m_comboMatVar) {
        const QString varName = merged.value(QStringLiteral("varName")).toString();
        if (!varName.isEmpty()) {
            int index = m_comboMatVar->findData(varName);
            if (index < 0) {
                m_comboMatVar->addItem(QStringLiteral("%1 (%2)").arg(varName, QStringLiteral("mat")), varName);
                index = m_comboMatVar->findData(varName);
            }
            if (index >= 0)
                m_comboMatVar->setCurrentIndex(index);
        }
    }
    if (m_comboVisionVar) {
        const QString varName = merged.value(QStringLiteral("varName")).toString();
        const QString valueType = merged.value(QStringLiteral("valueType")).toString();
        if (!varName.isEmpty()) {
            int index = m_comboVisionVar->findData(varName);
            if (index < 0) {
                m_comboVisionVar->addItem(varName, varName);
                index = m_comboVisionVar->findData(varName);
            }
            if (index >= 0) {
                if (!valueType.isEmpty())
                    m_comboVisionVar->setItemData(index, valueType, kVisionVarTypeRole);
                m_comboVisionVar->setCurrentIndex(index);
            }
        }
    }
    if (m_comboVisionVarType) {
        const QString valueType = merged.value(QStringLiteral("valueType")).toString();
        const int index = m_comboVisionVarType->findData(valueType);
        if (index >= 0)
            m_comboVisionVarType->setCurrentIndex(index);
    }
    if (m_comboMatSourceNode) {
        const int sourceIndex = m_comboMatSourceNode->findData(
            merged.value(QStringLiteral("sourceNodeId")).toString());
        if (sourceIndex >= 0)
            m_comboMatSourceNode->setCurrentIndex(sourceIndex);
        refreshMatSourceHint();
    }
    if (m_comboBoolSourceNode) {
        const int boolIndex = m_comboBoolSourceNode->findData(
            merged.value(QStringLiteral("boolSourceNodeId")).toString());
        if (boolIndex >= 0)
            m_comboBoolSourceNode->setCurrentIndex(boolIndex);
    }
    if (m_comboSerialPort)
        selectComboData(m_comboSerialPort, merged.value(QStringLiteral("serialPortId")).toString());
    if (m_spinMotorSpeed) {
        double speed = merged.value(QStringLiteral("speed")).toDouble(100.0);
        if (speed > 100.0)
            speed = speed * 100.0 / 6000.0;
        m_spinMotorSpeed->setValue(speed);
    }
    if (m_branchTable) {
        if (m_flowScene && m_flowNode)
            m_flowScene->alignBranchConnections(m_flowNode);
        const QJsonObject branchConfig = m_flowNode ? m_flowNode->config() : merged;
        populateBranchTable(branchConfig.value(QStringLiteral("branches")).toArray(),
                            merged.value(QStringLiteral("sourceNodeId")).toString());
    }
    if (m_pathSegmentTable) {
        QString saveFolder = merged.value(QStringLiteral("saveFolder")).toString().trimmed();
        QJsonArray segments = merged.value(QStringLiteral("pathSegments")).toArray();
        if (saveFolder.isEmpty() && !segments.isEmpty()) {
            const QJsonObject first = segments.at(0).toObject();
            if (first.value(QStringLiteral("type")).toString() == QStringLiteral("fixed")) {
                const QString value = first.value(QStringLiteral("value")).toString();
                if (value.contains(QLatin1Char('/')) || value.contains(QLatin1Char('\\'))) {
                    saveFolder = value;
                    segments.removeAt(0);
                }
            }
        }
        if (m_editSaveFolder)
            m_editSaveFolder->setText(saveFolder);
        populatePathSegmentTable(segments);
    }
}

void FlowNodeSettingsDialog::populateDisplayWindows()
{
    if (!m_comboDisplayWindow)
        return;

    m_comboDisplayWindow->clear();
    const AppSettings *settings = AppSettings::instance();
    const int rows = settings->layoutRows();
    const int cols = settings->layoutCols();
    const int count = rows * cols;
    for (int i = 0; i < count; ++i) {
        const int r = i / cols + 1;
        const int c = i % cols + 1;
        m_comboDisplayWindow->addItem(QStringLiteral("窗口 %1 (第%2行 第%3列)").arg(i + 1).arg(r).arg(c), i);
    }
}

void FlowNodeSettingsDialog::refreshMotorCurrentAngleLabel()
{
    if (!m_lblMotorCurrentAngle || !m_comboSerialPort)
        return;
    const QString portId = m_comboSerialPort->currentData().toString();
    if (portId.isEmpty()) {
        m_lblMotorCurrentAngle->setText(QStringLiteral("—"));
        return;
    }
    const double current = AppSettings::instance()->motorCurrentAngle(portId);
    m_lblMotorCurrentAngle->setText(QStringLiteral("%1°").arg(current, 0, 'f', 3));
}

void FlowNodeSettingsDialog::configurePathSegmentTable()
{
    if (!m_pathSegmentTable)
        return;

    m_pathSegmentTable->setObjectName(QStringLiteral("pathSegmentTable"));
    m_pathSegmentTable->setColumnCount(3);
    m_pathSegmentTable->setHorizontalHeaderLabels({
        QStringLiteral("#"),
        QStringLiteral("类型"),
        QStringLiteral("内容"),
    });
    m_pathSegmentTable->setSelectionBehavior(QAbstractItemView::SelectRows);
    m_pathSegmentTable->setSelectionMode(QAbstractItemView::SingleSelection);
    m_pathSegmentTable->setAlternatingRowColors(true);
    m_pathSegmentTable->setShowGrid(false);
    m_pathSegmentTable->verticalHeader()->setVisible(false);
    m_pathSegmentTable->verticalHeader()->setDefaultSectionSize(kBranchRowHeight);
    m_pathSegmentTable->setMinimumHeight(220);
    m_pathSegmentTable->setSizePolicy(QSizePolicy::Expanding, QSizePolicy::Expanding);
    m_pathSegmentTable->setColumnWidth(0, 40);
    QHeaderView *header = m_pathSegmentTable->horizontalHeader();
    header->setStretchLastSection(true);
    header->setMinimumSectionSize(120);
    header->setSectionResizeMode(0, QHeaderView::Fixed);
    header->setSectionResizeMode(1, QHeaderView::ResizeToContents);
}

void FlowNodeSettingsDialog::updatePathSegmentValueCell(int row, const QString &type,
                                                        const QJsonObject &segment)
{
    if (!m_pathSegmentTable || row < 0 || row >= m_pathSegmentTable->rowCount())
        return;

    QWidget *valueWidget = nullptr;
    if (type == QStringLiteral("fixed")) {
        auto *edit = new QLineEdit(m_pathSegmentTable);
        edit->setPlaceholderText(QStringLiteral("例如 ./images/ 或 .png"));
        edit->setText(segment.value(QStringLiteral("value")).toString());
        styleBranchTableWidget(edit, 180);
        valueWidget = wrapTableCell(m_pathSegmentTable, edit);
    } else if (type == QStringLiteral("source")) {
        auto *combo = createOutputSourceCombo(m_pathSegmentTable,
                                              segment.value(QStringLiteral("sourceNodeId")).toString());
        styleBranchComboBox(combo);
        valueWidget = wrapTableCell(m_pathSegmentTable, combo);
    } else if (type == QStringLiteral("plc")) {
        auto *combo = createPlcVariableCombo(m_pathSegmentTable,
                                             segment.value(QStringLiteral("variableId")).toString());
        styleBranchComboBox(combo);
        valueWidget = wrapTableCell(m_pathSegmentTable, combo);
    } else {
        auto *combo = new QComboBox(m_pathSegmentTable);
        combo->addItem(QStringLiteral("yyyyMMdd_HHmmss"), QStringLiteral("yyyyMMdd_HHmmss"));
        combo->addItem(QStringLiteral("yyyyMMdd"), QStringLiteral("yyyyMMdd"));
        combo->addItem(QStringLiteral("HHmmss"), QStringLiteral("HHmmss"));
        combo->addItem(QStringLiteral("yyyy-MM-dd_HH-mm-ss"), QStringLiteral("yyyy-MM-dd_HH-mm-ss"));
        styleBranchComboBox(combo);
        const QString format = segment.value(QStringLiteral("format")).toString(QStringLiteral("yyyyMMdd_HHmmss"));
        const int formatIndex = combo->findData(format);
        combo->setCurrentIndex(formatIndex >= 0 ? formatIndex : 0);
        valueWidget = wrapTableCell(m_pathSegmentTable, combo);
    }

    m_pathSegmentTable->setCellWidget(row, 2, valueWidget);
    attachTableRowSelection(m_pathSegmentTable, valueWidget);
}

void FlowNodeSettingsDialog::refreshPathSegmentRowIndices()
{
    if (!m_pathSegmentTable)
        return;

    QFont indexFont = m_pathSegmentTable->font();
    indexFont.setBold(true);

    for (int row = 0; row < m_pathSegmentTable->rowCount(); ++row) {
        auto *indexItem = m_pathSegmentTable->item(row, 0);
        if (!indexItem) {
            indexItem = new QTableWidgetItem();
            indexItem->setFlags(Qt::ItemIsEnabled | Qt::ItemIsSelectable);
            indexItem->setTextAlignment(Qt::AlignCenter);
            indexItem->setFont(indexFont);
            indexItem->setForeground(QColor(QStringLiteral("#ffd060")));
            m_pathSegmentTable->setItem(row, 0, indexItem);
        }
        indexItem->setText(QString::number(row + 1));
    }
}

void FlowNodeSettingsDialog::addPathSegmentRow(const QJsonObject &segment)
{
    if (!m_pathSegmentTable)
        return;

    const int row = m_pathSegmentTable->rowCount();
    m_pathSegmentTable->insertRow(row);

    const QString type = segment.value(QStringLiteral("type")).toString(QStringLiteral("fixed"));
    auto *typeCombo = new QComboBox(m_pathSegmentTable);
    typeCombo->addItem(QStringLiteral("固定文本"), QStringLiteral("fixed"));
    typeCombo->addItem(QStringLiteral("PLC 变量"), QStringLiteral("plc"));
    typeCombo->addItem(QStringLiteral("上游节点"), QStringLiteral("source"));
    typeCombo->addItem(QStringLiteral("时间"), QStringLiteral("time"));
    styleBranchComboBox(typeCombo);
    const int typeIndex = typeCombo->findData(type);
    typeCombo->setCurrentIndex(typeIndex >= 0 ? typeIndex : 0);
    QWidget *typeCell = wrapTableCell(m_pathSegmentTable, typeCombo);
    m_pathSegmentTable->setCellWidget(row, 1, typeCell);
    attachTableRowSelection(m_pathSegmentTable, typeCell);

    updatePathSegmentValueCell(row, typeCombo->currentData().toString(), segment);

    connect(typeCombo, QOverload<int>::of(&QComboBox::currentIndexChanged), this,
            [this, typeCombo](int) {
                if (!m_pathSegmentTable)
                    return;
                const int targetRow = tableRowForWidget(m_pathSegmentTable, typeCombo);
                if (targetRow < 0)
                    return;
                updatePathSegmentValueCell(targetRow, typeCombo->currentData().toString());
            });

    refreshPathSegmentRowIndices();
    m_pathSegmentTable->selectRow(row);
}

void FlowNodeSettingsDialog::populatePathSegmentTable(const QJsonArray &segments)
{
    if (!m_pathSegmentTable)
        return;

    m_pathSegmentTable->setRowCount(0);
    if (segments.isEmpty()) {
        addPathSegmentRow(defaultPathSegment(QStringLiteral("plc")));
        addPathSegmentRow(defaultPathSegment(QStringLiteral("time")));
        {
            QJsonObject extSegment = defaultPathSegment(QStringLiteral("fixed"));
            extSegment[QStringLiteral("value")] = QStringLiteral(".png");
            addPathSegmentRow(extSegment);
        }
        return;
    }

    for (const QJsonValue &value : segments)
        addPathSegmentRow(value.toObject());
}

QJsonArray FlowNodeSettingsDialog::pathSegmentTableToJson() const
{
    QJsonArray segments;
    if (!m_pathSegmentTable)
        return segments;

    for (int row = 0; row < m_pathSegmentTable->rowCount(); ++row) {
        const auto *typeCombo = branchCellWidget<QComboBox>(m_pathSegmentTable, row, 1);
        if (!typeCombo)
            continue;

        const QString type = typeCombo->currentData().toString();
        QJsonObject segment;
        segment[QStringLiteral("type")] = type;
        if (type == QStringLiteral("fixed")) {
            if (const auto *edit = branchCellWidget<QLineEdit>(m_pathSegmentTable, row, 2))
                segment[QStringLiteral("value")] = edit->text();
        } else if (type == QStringLiteral("source")) {
            if (const auto *combo = branchCellWidget<QComboBox>(m_pathSegmentTable, row, 2))
                segment[QStringLiteral("sourceNodeId")] = combo->currentData().toString();
        } else if (type == QStringLiteral("plc")) {
            if (const auto *combo = branchCellWidget<QComboBox>(m_pathSegmentTable, row, 2))
                segment[QStringLiteral("variableId")] = combo->currentData().toString();
        } else if (type == QStringLiteral("time")) {
            if (const auto *combo = branchCellWidget<QComboBox>(m_pathSegmentTable, row, 2))
                segment[QStringLiteral("format")] = combo->currentData().toString();
        }
        segments.append(segment);
    }
    return segments;
}

QWidget *FlowNodeSettingsDialog::buildPage(FlowNodeType type)
{
    auto *page = new QWidget(this);

    if (type == FlowNodeType::Branch) {
        auto *sectionTitle = new QLabel(QStringLiteral("分支条件"), page);
        sectionTitle->setStyleSheet(QStringLiteral("color: #e8edf2; font-size: 13px; font-weight: bold;"));

        auto *hintFrame = new QFrame(page);
        hintFrame->setObjectName(QStringLiteral("branchHintFrame"));
        auto *hintLayout = new QVBoxLayout(hintFrame);
        hintLayout->setContentsMargins(12, 10, 12, 10);
        hintLayout->setSpacing(4);

        auto *branchHint = new QLabel(
            QStringLiteral("序号与连线上数字一一对应（第 1 行 = 连线 1）。"
                           "输入源可选「读 PLC」或「读视觉变量」（支持 bool 等类型）；"
                           "bool 比较值可填 true/false、1/0。"
                           "请先在画布拖好分支连线；「执行分支」仅列出该分支已连接的子节点。"),
            hintFrame);
        branchHint->setWordWrap(true);
        branchHint->setStyleSheet(QStringLiteral("color: #9aabb8; font-size: 12px;"));
        hintLayout->addWidget(branchHint);

        m_branchTable = new QTableWidget(page);
        configureBranchTable();

        m_btnAddBranch = new QPushButton(QStringLiteral("＋ 添加条件"), page);
        m_btnRemoveBranch = new QPushButton(QStringLiteral("－ 删除选中"), page);
        m_btnAddBranch->setMinimumSize(108, 34);
        m_btnRemoveBranch->setMinimumSize(108, 34);
        m_btnAddBranch->setStyleSheet(QStringLiteral("padding: 4px 12px;"));
        m_btnRemoveBranch->setStyleSheet(QStringLiteral("padding: 4px 12px;"));
        connect(m_btnAddBranch, &QPushButton::clicked, this, [this]() {
            addBranchRow(defaultBranchEntry(QStringLiteral("分支%1").arg(m_branchTable->rowCount() + 1)));
        });
        connect(m_btnRemoveBranch, &QPushButton::clicked, this, [this]() {
            const int row = m_branchTable->currentRow();
            if (row >= 0) {
                if (m_flowScene && m_flowNode)
                    m_flowScene->removeBranchConnectionAt(m_flowNode, row);
                m_branchTable->removeRow(row);
                refreshBranchRowIndices();
            }
            if (m_branchTable->rowCount() == 0)
                addBranchRow(defaultBranchEntry(QStringLiteral("分支1")));
        });

        auto *btnRow = new QHBoxLayout;
        btnRow->setContentsMargins(0, 4, 0, 0);
        btnRow->setSpacing(12);
        btnRow->addWidget(m_btnAddBranch);
        btnRow->addWidget(m_btnRemoveBranch);
        btnRow->addStretch();

        auto *wrap = new QVBoxLayout(page);
        wrap->setContentsMargins(0, 0, 0, 0);
        wrap->setSpacing(12);
        wrap->addWidget(sectionTitle);
        wrap->addWidget(hintFrame);
        wrap->addWidget(m_branchTable, 1);
        wrap->addLayout(btnRow);
        page->setStyleSheet(branchTableStyleSheet());
        return page;
    }

    if (type == FlowNodeType::SaveImage) {
        auto *imageTitle = new QLabel(QStringLiteral("图像来源"), page);
        imageTitle->setStyleSheet(QStringLiteral("color: #e8edf2; font-size: 13px; font-weight: bold;"));

        m_comboMatSourceNode = createMatSourceCombo(page, QString());
        connect(m_comboMatSourceNode, QOverload<int>::of(&QComboBox::currentIndexChanged),
                this, [this](int) { refreshMatSourceHint(); });

        m_lblMatSourceHint = new QLabel(page);
        m_lblMatSourceHint->setWordWrap(true);
        m_lblMatSourceHint->setStyleSheet(QStringLiteral("color: #8a9aaa; font-size: 12px;"));

        auto *imageHint = new QLabel(
            QStringLiteral("请指定上游 mat 读视觉变量节点（多个 mat 时需手动选择）"),
            page);
        imageHint->setWordWrap(true);
        imageHint->setStyleSheet(QStringLiteral("color: #8a9aaa; font-size: 12px;"));

        auto *folderTitle = new QLabel(QStringLiteral("保存文件夹"), page);
        folderTitle->setStyleSheet(QStringLiteral("color: #e8edf2; font-size: 13px; font-weight: bold; margin-top: 8px;"));

        m_editSaveFolder = new QLineEdit(page);
        m_editSaveFolder->setPlaceholderText(QStringLiteral("请选择或输入保存目录（必填）"));
        m_editSaveFolder->setMinimumHeight(36);

        m_btnBrowseSaveFolder = new QPushButton(QStringLiteral("浏览…"), page);
        m_btnBrowseSaveFolder->setMinimumSize(88, 36);
        connect(m_btnBrowseSaveFolder, &QPushButton::clicked, this, &FlowNodeSettingsDialog::onBrowseSaveFolder);

        auto *folderRow = new QHBoxLayout;
        folderRow->setSpacing(8);
        folderRow->addWidget(m_editSaveFolder, 1);
        folderRow->addWidget(m_btnBrowseSaveFolder);

        auto *fileTitle = new QLabel(QStringLiteral("文件名片段"), page);
        fileTitle->setStyleSheet(QStringLiteral("color: #e8edf2; font-size: 13px; font-weight: bold; margin-top: 8px;"));

        auto *pathHint = new QLabel(
            QStringLiteral("在固定文件夹下拼接文件名，可组合 PLC 变量、时间、固定后缀等；目录不存在时自动创建"),
            page);
        pathHint->setWordWrap(true);
        pathHint->setStyleSheet(QStringLiteral("color: #8a9aaa; font-size: 12px;"));

        m_pathSegmentTable = new QTableWidget(page);
        configurePathSegmentTable();

        m_btnAddPathSegment = new QPushButton(QStringLiteral("＋ 添加片段"), page);
        m_btnRemovePathSegment = new QPushButton(QStringLiteral("－ 删除选中"), page);
        m_btnAddPathSegment->setMinimumSize(108, 34);
        m_btnRemovePathSegment->setMinimumSize(108, 34);
        connect(m_btnAddPathSegment, &QPushButton::clicked, this, [this]() {
            addPathSegmentRow(defaultPathSegment(QStringLiteral("fixed")));
        });
        connect(m_btnRemovePathSegment, &QPushButton::clicked, this, [this]() {
            const int row = m_pathSegmentTable->currentRow();
            if (row < 0) {
                QMessageBox::information(this, QStringLiteral("删除片段"),
                                         QStringLiteral("请先点击要删除的文件名片段行（左侧序号列或该行控件）"));
                return;
            }
            m_pathSegmentTable->removeRow(row);
            refreshPathSegmentRowIndices();
            if (m_pathSegmentTable->rowCount() > 0) {
                const int nextRow = qMin(row, m_pathSegmentTable->rowCount() - 1);
                m_pathSegmentTable->selectRow(nextRow);
            }
        });

        auto *pathBtnRow = new QHBoxLayout;
        pathBtnRow->setContentsMargins(0, 4, 0, 0);
        pathBtnRow->setSpacing(12);
        pathBtnRow->addWidget(m_btnAddPathSegment);
        pathBtnRow->addWidget(m_btnRemovePathSegment);
        pathBtnRow->addStretch();

        auto *wrap = new QVBoxLayout(page);
        wrap->setContentsMargins(0, 0, 0, 0);
        wrap->setSpacing(10);
        wrap->addWidget(imageTitle);
        wrap->addWidget(imageHint);
        wrap->addWidget(new QLabel(QStringLiteral("上游 mat 来源"), page));
        wrap->addWidget(m_comboMatSourceNode);
        wrap->addWidget(m_lblMatSourceHint);
        wrap->addWidget(folderTitle);
        wrap->addLayout(folderRow);
        wrap->addWidget(fileTitle);
        wrap->addWidget(pathHint);
        wrap->addWidget(m_pathSegmentTable, 1);
        wrap->addLayout(pathBtnRow);
        page->setStyleSheet(branchTableStyleSheet());
        return page;
    }

    auto *layout = new QFormLayout(page);

    switch (type) {
    case FlowNodeType::ReadPlc:
        m_comboPlcVarRead = new QComboBox(page);
        for (const PlcVariableEntry &entry : AppSettings::instance()->plcVariables())
            m_comboPlcVarRead->addItem(entry.name, entry.id);
        layout->addRow(QStringLiteral("PLC 变量:"), m_comboPlcVarRead);
        break;
    case FlowNodeType::WritePlc:
        m_comboPlcVarWrite = new QComboBox(page);
        for (const PlcVariableEntry &entry : AppSettings::instance()->plcVariables())
            m_comboPlcVarWrite->addItem(entry.name, entry.id);
        layout->addRow(QStringLiteral("PLC 变量:"), m_comboPlcVarWrite);
        if (m_flowScene && m_flowNode) {
            m_inputBindingsPanel = new FlowInputBindingsPanel(type, m_flowScene, m_flowNode, page);
            layout->addRow(m_inputBindingsPanel);
        }
        break;
    case FlowNodeType::ReadImage:
        m_editVarName = new QLineEdit(page);
        m_editVarName->setPlaceholderText(QStringLiteral("视觉平台变量名"));
        layout->addRow(QStringLiteral("图像变量:"), m_editVarName);
        break;
    case FlowNodeType::VisionProcess:
        m_comboVisionProcessServer = new QComboBox(page);
        populateVisionServerCombo(m_comboVisionProcessServer);
        layout->addRow(QStringLiteral("视觉服务器:"), m_comboVisionProcessServer);
        layout->addRow(QStringLiteral("运行指令:"),
                       new QLabel(QStringLiteral("run_once → 等待 status_update(completed)"), page));
        break;
    case FlowNodeType::Delay:
        if (m_flowScene && m_flowNode) {
            m_inputBindingsPanel = new FlowInputBindingsPanel(type, m_flowScene, m_flowNode, page);
            layout->addRow(m_inputBindingsPanel);
        }
        break;
    case FlowNodeType::DisplayView: {
        m_comboMatSourceNode = createMatSourceCombo(page, QString());
        connect(m_comboMatSourceNode, QOverload<int>::of(&QComboBox::currentIndexChanged),
                this, [this](int) { refreshMatSourceHint(); });

        m_lblMatSourceHint = new QLabel(page);
        m_lblMatSourceHint->setWordWrap(true);
        m_lblMatSourceHint->setStyleSheet(QStringLiteral("color: #8a9aaa; font-size: 12px;"));

        m_comboDisplayWindow = new QComboBox(page);
        populateDisplayWindows();

        m_comboBoolSourceNode = createBoolSourceCombo(page, QString());

        layout->addRow(QStringLiteral("上游 mat 来源:"), m_comboMatSourceNode);
        layout->addRow(QStringLiteral(""), m_lblMatSourceHint);
        layout->addRow(QStringLiteral("读视觉变量结果:"), m_comboBoolSourceNode);
        layout->addRow(QStringLiteral(""),
                       new QLabel(QStringLiteral("绑定读视觉变量输出；true/1=OK，false/0=NG；↑ 表示上游连线"), page));
        layout->addRow(QStringLiteral("显示窗口:"), m_comboDisplayWindow);
        break;
    }
    case FlowNodeType::ReadVisionVar: {
        m_comboVisionServer = new QComboBox(page);
        populateVisionServerCombo(m_comboVisionServer);

        m_btnFetchMatVars = new QPushButton(QStringLiteral("获取输出变量"), page);
        m_lblFetchStatus = new QLabel(QStringLiteral("请选择服务器并获取可读取的输出变量"), page);
        m_lblFetchStatus->setWordWrap(true);
        m_lblFetchStatus->setStyleSheet(QStringLiteral("color: #8a9aaa; font-size: 12px;"));

        m_comboVisionVar = new QComboBox(page);
        connect(m_btnFetchMatVars, &QPushButton::clicked, this, &FlowNodeSettingsDialog::onFetchVisionVariables);

        layout->addRow(QStringLiteral("视觉服务器:"), m_comboVisionServer);
        layout->addRow(QStringLiteral(""), m_btnFetchMatVars);
        layout->addRow(QStringLiteral(""), m_lblFetchStatus);
        layout->addRow(QStringLiteral("输出变量:"), m_comboVisionVar);
        break;
    }
    case FlowNodeType::WriteVisionVar: {
        m_comboVisionServer = new QComboBox(page);
        populateVisionServerCombo(m_comboVisionServer);

        m_btnFetchMatVars = new QPushButton(QStringLiteral("获取输入变量"), page);
        m_lblFetchStatus = new QLabel(QStringLiteral("请选择服务器并获取可写入的输入变量"), page);
        m_lblFetchStatus->setWordWrap(true);
        m_lblFetchStatus->setStyleSheet(QStringLiteral("color: #8a9aaa; font-size: 12px;"));

        m_comboVisionVar = new QComboBox(page);
        m_comboVisionVarType = new QComboBox(page);
        m_comboVisionVarType->addItem(QStringLiteral("自动"), QString());
        m_comboVisionVarType->addItem(QStringLiteral("int"), QStringLiteral("int"));
        m_comboVisionVarType->addItem(QStringLiteral("double"), QStringLiteral("double"));
        m_comboVisionVarType->addItem(QStringLiteral("string"), QStringLiteral("string"));
        m_comboVisionVarType->addItem(QStringLiteral("bool"), QStringLiteral("bool"));

        connect(m_btnFetchMatVars, &QPushButton::clicked, this, &FlowNodeSettingsDialog::onFetchVisionVariables);

        layout->addRow(QStringLiteral("视觉服务器:"), m_comboVisionServer);
        layout->addRow(QStringLiteral(""), m_btnFetchMatVars);
        layout->addRow(QStringLiteral(""), m_lblFetchStatus);
        layout->addRow(QStringLiteral("输入变量:"), m_comboVisionVar);
        layout->addRow(QStringLiteral("数据类型:"), m_comboVisionVarType);
        if (m_flowScene && m_flowNode) {
            m_inputBindingsPanel = new FlowInputBindingsPanel(type, m_flowScene, m_flowNode, page);
            layout->addRow(m_inputBindingsPanel);
        }
        break;
    }
    case FlowNodeType::ConvertAngle: {
        auto styleAngleSpin = [](QDoubleSpinBox *spin) {
            spin->setMinimumWidth(180);
            spin->setMinimumHeight(40);
        };

        if (m_flowScene && m_flowNode) {
            m_inputBindingsPanel = new FlowInputBindingsPanel(type, m_flowScene, m_flowNode, page);
            layout->addRow(m_inputBindingsPanel);
        }

        m_comboSerialPort = new QComboBox(page);
        m_comboSerialPort->setMinimumWidth(180);
        populateSerialPortCombo(m_comboSerialPort);

        m_spinMotorSpeed = new QDoubleSpinBox(page);
        m_spinMotorSpeed->setRange(0.0, 100.0);
        m_spinMotorSpeed->setDecimals(0);
        m_spinMotorSpeed->setSuffix(QStringLiteral(" %"));
        m_spinMotorSpeed->setValue(100.0);
        styleAngleSpin(m_spinMotorSpeed);

        auto *hint = new QLabel(
            QStringLiteral("帧内发送绝对目标角(0~360°)；完成后将该串口当前角度更新为目标角度"),
            page);
        hint->setWordWrap(true);
        hint->setStyleSheet(QStringLiteral("color: #8a9aaa; font-size: 12px;"));

        m_lblMotorCurrentAngle = new QLabel(page);
        m_lblMotorCurrentAngle->setStyleSheet(QStringLiteral("color: #9ab0c8; font-size: 12px;"));
        connect(m_comboSerialPort, QOverload<int>::of(&QComboBox::currentIndexChanged), this,
                [this](int) { refreshMotorCurrentAngleLabel(); });

        layout->addRow(QStringLiteral("串口:"), m_comboSerialPort);
        layout->addRow(QStringLiteral("当前角度:"), m_lblMotorCurrentAngle);
        layout->addRow(QStringLiteral("速度:"), m_spinMotorSpeed);
        layout->addRow(hint);
        refreshMotorCurrentAngleLabel();
        break;
    }
    case FlowNodeType::HomeAngle: {
        auto styleAngleSpin = [](QDoubleSpinBox *spin) {
            spin->setMinimumWidth(180);
            spin->setMinimumHeight(40);
        };

        if (m_flowScene && m_flowNode) {
            m_inputBindingsPanel = new FlowInputBindingsPanel(type, m_flowScene, m_flowNode, page);
            layout->addRow(m_inputBindingsPanel);
        }

        m_comboSerialPort = new QComboBox(page);
        m_comboSerialPort->setMinimumWidth(180);
        populateSerialPortCombo(m_comboSerialPort);

        m_spinMotorSpeed = new QDoubleSpinBox(page);
        m_spinMotorSpeed->setRange(0.0, 100.0);
        m_spinMotorSpeed->setDecimals(0);
        m_spinMotorSpeed->setSuffix(QStringLiteral(" %"));
        m_spinMotorSpeed->setValue(100.0);
        styleAngleSpin(m_spinMotorSpeed);

        auto *hint = new QLabel(
            QStringLiteral("先按输入角度发送转动指令，再将该串口当前角度标为 0"),
            page);
        hint->setWordWrap(true);
        hint->setStyleSheet(QStringLiteral("color: #8a9aaa; font-size: 12px;"));

        m_lblMotorCurrentAngle = new QLabel(page);
        m_lblMotorCurrentAngle->setStyleSheet(QStringLiteral("color: #9ab0c8; font-size: 12px;"));
        connect(m_comboSerialPort, QOverload<int>::of(&QComboBox::currentIndexChanged), this,
                [this](int) { refreshMotorCurrentAngleLabel(); });

        layout->addRow(QStringLiteral("串口:"), m_comboSerialPort);
        layout->addRow(QStringLiteral("当前角度:"), m_lblMotorCurrentAngle);
        layout->addRow(QStringLiteral("速度:"), m_spinMotorSpeed);
        layout->addRow(hint);
        refreshMotorCurrentAngleLabel();
        break;
    }
    default:
        layout->addRow(new QLabel(QStringLiteral("此节点无需额外参数"), page));
        break;
    }

    return page;
}

void FlowNodeSettingsDialog::onBrowseSaveFolder()
{
    const QString current = m_editSaveFolder ? m_editSaveFolder->text().trimmed() : QString();
    const QString dir = QFileDialog::getExistingDirectory(
        this, QStringLiteral("选择保存文件夹"), current.isEmpty() ? QDir::homePath() : current);
    if (!dir.isEmpty() && m_editSaveFolder)
        m_editSaveFolder->setText(dir);
}

void FlowNodeSettingsDialog::onFetchVisionVariables()
{
    if (!m_comboVisionServer || m_comboVisionServer->currentData().toString().isEmpty()) {
        QMessageBox::warning(this, QStringLiteral("提示"), QStringLiteral("请先选择视觉服务器"));
        return;
    }

    const QString serverId = m_comboVisionServer->currentData().toString();
    VisionServerEntry server;
    for (const VisionServerEntry &entry : AppSettings::instance()->visionServers()) {
        if (entry.id == serverId) {
            server = entry;
            break;
        }
    }
    if (server.id.isEmpty()) {
        QMessageBox::warning(this, QStringLiteral("错误"), QStringLiteral("视觉服务器不存在"));
        return;
    }

    m_btnFetchMatVars->setEnabled(false);
    m_lblFetchStatus->setText(QStringLiteral("正在连接 %1 并获取变量...").arg(server.displayText()));
    QApplication::processEvents();

    VisionClientManager *manager = VisionClientManager::instance();
    VisionClient *client = manager->clientForServer(serverId);
    if (client && !manager->isConnected(serverId)) {
        manager->connectServer(serverId);

        QEventLoop loop;
        QTimer timer;
        timer.setSingleShot(true);
        bool connected = false;

        const QMetaObject::Connection conn = connect(client, &VisionClient::connected, &loop, [&]() {
            connected = true;
            loop.quit();
        });
        connect(&timer, &QTimer::timeout, &loop, &QEventLoop::quit);
        timer.start(8000);
        loop.exec();
        disconnect(conn);

        if (connected)
            m_lblFetchStatus->setText(QStringLiteral("正在从 %1 获取变量...").arg(server.displayText()));
        QApplication::processEvents();
    } else if (client && manager->isConnected(serverId)) {
        m_lblFetchStatus->setText(QStringLiteral("正在从已连接的 %1 获取变量...").arg(server.displayText()));
        QApplication::processEvents();
    }

    const bool useConnectedClient = client && client->isConnected();

    QVector<VisionVariableInfo> variables;
    QString errorMessage;
    bool ok = false;
    if (m_type == FlowNodeType::DisplayView) {
        if (useConnectedClient)
            ok = VisionVariableFetcher::fetchMatVariables(client, &variables, &errorMessage);
        else
            ok = VisionVariableFetcher::fetchMatVariables(server.host, server.port, &variables, &errorMessage);
    } else if (m_type == FlowNodeType::ReadVisionVar) {
        if (useConnectedClient)
            ok = VisionVariableFetcher::fetchVariables(client, &variables, &errorMessage,
                                                       QStringLiteral("output"));
        else
            ok = VisionVariableFetcher::fetchVariables(server.host, server.port, &variables, &errorMessage,
                                                       QStringLiteral("output"));
    } else if (m_type == FlowNodeType::WriteVisionVar) {
        if (useConnectedClient)
            ok = VisionVariableFetcher::fetchVariables(client, &variables, &errorMessage,
                                                       QStringLiteral("input"));
        else
            ok = VisionVariableFetcher::fetchVariables(server.host, server.port, &variables, &errorMessage,
                                                       QStringLiteral("input"));
    }
    m_btnFetchMatVars->setEnabled(true);

    if (!ok) {
        m_lblFetchStatus->setText(errorMessage);
        QMessageBox::warning(this, QStringLiteral("获取失败"), errorMessage);
        return;
    }

    QComboBox *targetCombo = (m_type == FlowNodeType::DisplayView)
                                 ? m_comboMatVar
                                 : m_comboVisionVar;
    if (!targetCombo)
        return;

    targetCombo->clear();
    for (const VisionVariableInfo &info : variables) {
        QString label;
        if (info.type.isEmpty() && info.transferType.isEmpty())
            label = info.name;
        else if (info.transferType.isEmpty())
            label = QStringLiteral("%1 (%2)").arg(info.name, info.type);
        else if (info.type.isEmpty())
            label = QStringLiteral("%1 [%2]").arg(info.name, info.transferType);
        else
            label = QStringLiteral("%1 (%2, %3)").arg(info.name, info.type, info.transferType);
        targetCombo->addItem(label, info.name);
        const int itemIndex = targetCombo->count() - 1;
        if (!info.type.isEmpty())
            targetCombo->setItemData(itemIndex, info.type, kVisionVarTypeRole);
    }

    if (m_type == FlowNodeType::DisplayView)
        m_lblFetchStatus->setText(QStringLiteral("已获取 %1 个 mat/image 变量").arg(variables.size()));
    else if (m_type == FlowNodeType::ReadVisionVar)
        m_lblFetchStatus->setText(QStringLiteral("已获取 %1 个输出变量").arg(variables.size()));
    else
        m_lblFetchStatus->setText(QStringLiteral("已获取 %1 个输入变量").arg(variables.size()));
}

void FlowNodeSettingsDialog::setRunEnabled(bool enabled)
{
    if (m_btnRun)
        m_btnRun->setEnabled(enabled);
}

bool FlowNodeSettingsDialog::validateInputs(QString *errorMessage) const
{
    if (m_editTitle->text().trimmed().isEmpty()) {
        if (errorMessage)
            *errorMessage = QStringLiteral("节点名称不能为空");
        return false;
    }
    if (m_type == FlowNodeType::ReadPlc && m_comboPlcVarRead && m_comboPlcVarRead->currentIndex() < 0) {
        if (errorMessage)
            *errorMessage = QStringLiteral("请选择 PLC 变量");
        return false;
    }
    if (m_type == FlowNodeType::WritePlc && m_comboPlcVarWrite && m_comboPlcVarWrite->currentIndex() < 0) {
        if (errorMessage)
            *errorMessage = QStringLiteral("请选择 PLC 变量");
        return false;
    }
    if (m_type == FlowNodeType::ReadImage && m_editVarName && m_editVarName->text().trimmed().isEmpty()) {
        if (errorMessage)
            *errorMessage = QStringLiteral("请填写图像变量名");
        return false;
    }
    if (m_type == FlowNodeType::VisionProcess
        && (!m_comboVisionProcessServer
            || m_comboVisionProcessServer->currentData().toString().isEmpty())) {
        if (errorMessage)
            *errorMessage = QStringLiteral("请选择视觉服务器");
        return false;
    }
    if (m_type == FlowNodeType::DisplayView) {
        if (!m_comboMatSourceNode || m_comboMatSourceNode->currentData().toString().isEmpty()) {
            if (errorMessage)
                *errorMessage = QStringLiteral("请选择 mat 来源");
            return false;
        }
        if (!m_comboDisplayWindow || m_comboDisplayWindow->currentIndex() < 0) {
            if (errorMessage)
                *errorMessage = QStringLiteral("请选择显示窗口");
            return false;
        }
    }
    if (m_type == FlowNodeType::SaveImage) {
        if (!m_comboMatSourceNode || m_comboMatSourceNode->currentData().toString().isEmpty()) {
            if (errorMessage)
                *errorMessage = QStringLiteral("请选择 mat 来源");
            return false;
        }
        if (!m_editSaveFolder || m_editSaveFolder->text().trimmed().isEmpty()) {
            if (errorMessage)
                *errorMessage = QStringLiteral("请选择保存文件夹");
            return false;
        }
        if (!m_pathSegmentTable || m_pathSegmentTable->rowCount() == 0) {
            if (errorMessage)
                *errorMessage = QStringLiteral("请至少添加一个文件名片段");
            return false;
        }
    }
    if (m_type == FlowNodeType::ReadVisionVar) {
        if (!m_comboVisionServer || m_comboVisionServer->currentData().toString().isEmpty()) {
            if (errorMessage)
                *errorMessage = QStringLiteral("请选择视觉服务器");
            return false;
        }
        if (!m_comboVisionVar || m_comboVisionVar->currentIndex() < 0) {
            if (errorMessage)
                *errorMessage = QStringLiteral("请选择要读取的视觉变量");
            return false;
        }
    }
    if (m_type == FlowNodeType::WriteVisionVar) {
        if (!m_comboVisionServer || m_comboVisionServer->currentData().toString().isEmpty()) {
            if (errorMessage)
                *errorMessage = QStringLiteral("请选择视觉服务器");
            return false;
        }
        if (!m_comboVisionVar || m_comboVisionVar->currentIndex() < 0) {
            if (errorMessage)
                *errorMessage = QStringLiteral("请选择要写入的视觉变量");
            return false;
        }
        if (m_inputBindingsPanel && !m_inputBindingsPanel->validateBindings(errorMessage))
            return false;
    }
    if (m_type == FlowNodeType::Branch) {
        if (!m_branchTable || m_branchTable->rowCount() == 0) {
            if (errorMessage)
                *errorMessage = QStringLiteral("请至少添加一个分支条件");
            return false;
        }
        for (int row = 0; row < m_branchTable->rowCount(); ++row) {
            const auto *sourceCombo = branchCellWidget<QComboBox>(m_branchTable, row, 2);
            if (!sourceCombo || sourceCombo->currentData().toString().isEmpty()) {
                if (errorMessage)
                    *errorMessage = QStringLiteral("请为每条分支条件选择输入源（读 PLC 或读视觉变量）");
                return false;
            }
        }
    }
    if (m_type == FlowNodeType::ConvertAngle || m_type == FlowNodeType::HomeAngle) {
        if (!m_comboSerialPort || m_comboSerialPort->currentData().toString().isEmpty()) {
            if (errorMessage)
                *errorMessage = QStringLiteral("请选择串口");
            return false;
        }
        if (m_inputBindingsPanel && !m_inputBindingsPanel->validateBindings(errorMessage))
            return false;
    }
    if ((m_type == FlowNodeType::WritePlc || m_type == FlowNodeType::Delay)
        && m_inputBindingsPanel && !m_inputBindingsPanel->validateBindings(errorMessage)) {
        return false;
    }
    return true;
}

void FlowNodeSettingsDialog::onRunClicked()
{
    QString errorMessage;
    if (!validateInputs(&errorMessage)) {
        QMessageBox::warning(this, QStringLiteral("无法运行"), errorMessage);
        return;
    }
    emit runRequested();
}

QString FlowNodeSettingsDialog::title() const
{
    return m_editTitle->text().trimmed();
}

QJsonObject FlowNodeSettingsDialog::config() const
{
    QJsonObject config = defaultConfigForNodeType(m_type);
    switch (m_type) {
    case FlowNodeType::ReadPlc:
        if (m_comboPlcVarRead)
            config[QStringLiteral("variableId")] = m_comboPlcVarRead->currentData().toString();
        break;
    case FlowNodeType::WritePlc:
        if (m_comboPlcVarWrite)
            config[QStringLiteral("variableId")] = m_comboPlcVarWrite->currentData().toString();
        break;
    case FlowNodeType::ReadImage:
        if (m_editVarName)
            config[QStringLiteral("varName")] = m_editVarName->text().trimmed();
        break;
    case FlowNodeType::VisionProcess:
        if (m_comboVisionProcessServer)
            config[QStringLiteral("serverId")] = m_comboVisionProcessServer->currentData().toString();
        break;
    case FlowNodeType::Delay:
        break;
    case FlowNodeType::Branch:
        config[QStringLiteral("branches")] = branchTableToJson();
        break;
    case FlowNodeType::DisplayView:
        if (m_comboMatSourceNode)
            config[QStringLiteral("sourceNodeId")] = m_comboMatSourceNode->currentData().toString();
        if (m_comboBoolSourceNode)
            config[QStringLiteral("boolSourceNodeId")] = m_comboBoolSourceNode->currentData().toString();
        if (m_comboDisplayWindow)
            config[QStringLiteral("windowIndex")] = m_comboDisplayWindow->currentData().toInt();
        break;
    case FlowNodeType::ReadVisionVar:
        if (m_comboVisionServer)
            config[QStringLiteral("serverId")] = m_comboVisionServer->currentData().toString();
        if (m_comboVisionVar) {
            config[QStringLiteral("varName")] = m_comboVisionVar->currentData().toString();
            config[QStringLiteral("valueType")] = m_comboVisionVar->currentData(kVisionVarTypeRole).toString();
        }
        break;
    case FlowNodeType::WriteVisionVar:
        if (m_comboVisionServer)
            config[QStringLiteral("serverId")] = m_comboVisionServer->currentData().toString();
        if (m_comboVisionVar)
            config[QStringLiteral("varName")] = m_comboVisionVar->currentData().toString();
        if (m_comboVisionVarType)
            config[QStringLiteral("valueType")] = m_comboVisionVarType->currentData().toString();
        break;
    case FlowNodeType::ConvertAngle:
        if (m_comboSerialPort)
            config[QStringLiteral("serialPortId")] = m_comboSerialPort->currentData().toString();
        if (m_spinMotorSpeed)
            config[QStringLiteral("speed")] = m_spinMotorSpeed->value();
        break;
    case FlowNodeType::HomeAngle:
        if (m_comboSerialPort)
            config[QStringLiteral("serialPortId")] = m_comboSerialPort->currentData().toString();
        if (m_spinMotorSpeed)
            config[QStringLiteral("speed")] = m_spinMotorSpeed->value();
        break;
    case FlowNodeType::SaveImage:
        if (m_comboMatSourceNode)
            config[QStringLiteral("sourceNodeId")] = m_comboMatSourceNode->currentData().toString();
        if (m_editSaveFolder)
            config[QStringLiteral("saveFolder")] = m_editSaveFolder->text().trimmed();
        config[QStringLiteral("pathSegments")] = pathSegmentTableToJson();
        break;
    default:
        break;
    }
    if (m_chkModuleEnabled)
        config[QStringLiteral("enabled")] = m_chkModuleEnabled->isChecked();
    if (m_inputBindingsPanel)
        m_inputBindingsPanel->saveToConfig(&config);
    return config;
}
