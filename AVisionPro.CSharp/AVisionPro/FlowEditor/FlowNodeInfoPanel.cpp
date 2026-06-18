#include "FlowNodeInfoPanel.h"
#include "FlowScene.h"
#include "FlowNodeItem.h"
#include "FlowNodePortMap.h"
#include "FlowRunnerManager.h"
#include "FlowRunner.h"
#include "Settings/AppSettingsSignals.h"

#include <QLabel>
#include <QScrollArea>
#include <QVBoxLayout>

namespace {

FlowNodePortContext buildPortContext(FlowScene *scene, FlowNodeItem *node, const QString &flowId)
{
    FlowNodePortContext ctx;
    ctx.scene = scene;

    FlowRunner *runner = FlowRunnerManager::instance()->runnerForFlow(flowId);
    if (runner) {
        bool running = false;
        QMetaObject::invokeMethod(runner, "isRunning", Qt::BlockingQueuedConnection,
                                  Q_RETURN_ARG(bool, running));
        if (running) {
            QJsonObject liveInputs;
            QJsonObject liveOutputs;
            QMetaObject::invokeMethod(runner, "nodeInputs", Qt::BlockingQueuedConnection,
                                      Q_RETURN_ARG(QJsonObject, liveInputs),
                                      Q_ARG(QString, node->nodeId()));
            QMetaObject::invokeMethod(runner, "nodeOutputs", Qt::BlockingQueuedConnection,
                                      Q_RETURN_ARG(QJsonObject, liveOutputs),
                                      Q_ARG(QString, node->nodeId()));
            if (!liveInputs.isEmpty())
                ctx.runtimeInputs.insert(node->nodeId(), liveInputs);
            if (!liveOutputs.isEmpty())
                ctx.runtimeOutputs.insert(node->nodeId(), liveOutputs);
        }
    }

    if (!node->runtimeInputs().isEmpty())
        ctx.runtimeInputs.insert(node->nodeId(), node->runtimeInputs());
    if (!node->runtimeOutputs().isEmpty())
        ctx.runtimeOutputs.insert(node->nodeId(), node->runtimeOutputs());

    if (scene) {
        for (FlowNodeItem *other : scene->sortedNodesTopDown()) {
            if (!other->runtimeOutputs().isEmpty())
                ctx.runtimeOutputs.insert(other->nodeId(), other->runtimeOutputs());
        }
    }

    return ctx;
}

struct InfoCategory {
    QString title;
    QStringList lines;
};

QString formatCategories(const QVector<InfoCategory> &categories)
{
    auto htmlEscape = [](const QString &text) {
        QString escaped = text;
        escaped.replace(QLatin1Char('&'), QStringLiteral("&amp;"));
        escaped.replace(QLatin1Char('<'), QStringLiteral("&lt;"));
        escaped.replace(QLatin1Char('>'), QStringLiteral("&gt;"));
        return escaped;
    };

    QString html;
    for (const InfoCategory &category : categories) {
        if (category.title.isEmpty())
            continue;
        html += QStringLiteral("<div style='margin-bottom:10px;'>");
        html += QStringLiteral("<div style='color:#7a8898;font-size:11px;font-weight:bold;margin-bottom:4px;'>%1</div>")
                    .arg(htmlEscape(category.title));
        if (category.lines.isEmpty()) {
            html += QStringLiteral("<div style='color:#6a7888;font-size:12px;'>无</div>");
        } else {
            for (const QString &line : category.lines)
                html += QStringLiteral("<div style='margin-bottom:3px;color:#c8d4e0;font-size:12px;'>%1</div>")
                            .arg(htmlEscape(line));
        }
        html += QStringLiteral("</div>");
    }
    if (html.isEmpty())
        return QStringLiteral("<span style='color:#6a7888;'>无</span>");
    return html;
}

void appendConfigDetails(FlowNodeItem *node, QVector<InfoCategory> *categories)
{
    InfoCategory basic;
    basic.title = QStringLiteral("基本信息");
    basic.lines.append(QStringLiteral("节点 ID: %1").arg(node->nodeId()));
    basic.lines.append(QStringLiteral("模块类型: %1").arg(flowNodeTypeName(node->nodeType())));
    basic.lines.append(QStringLiteral("分类: %1").arg(flowNodeCategoryName(flowNodeCategory(node->nodeType()))));
    basic.lines.append(QStringLiteral("启用: %1").arg(node->isModuleEnabled() ? QStringLiteral("是")
                                                                               : QStringLiteral("否（流程跳过）")));
    categories->append(basic);
}

QVector<InfoCategory> buildConnectionCategories(FlowScene *scene, FlowNodeItem *node)
{
    QVector<InfoCategory> categories;
    if (!scene)
        return categories;

    InfoCategory upstreamConn;
    upstreamConn.title = QStringLiteral("上游");
    for (FlowNodeItem *pred : scene->predecessorNodes(node))
        upstreamConn.lines.append(QStringLiteral("← %1（%2）").arg(pred->title(), flowNodeTypeName(pred->nodeType())));
    categories.append(upstreamConn);

    InfoCategory downstreamConn;
    downstreamConn.title = QStringLiteral("下游");
    for (const FlowNodeLink &link : scene->outgoingLinks(node)) {
        if (!link.node)
            continue;
        QString line = QStringLiteral("→ %1（%2）").arg(link.node->title(), flowNodeTypeName(link.node->nodeType()));
        if (link.branchIndex >= 0)
            line += QStringLiteral(" [连线 %1]").arg(branchIndexMark(link.branchIndex));
        downstreamConn.lines.append(line);
    }
    categories.append(downstreamConn);
    return categories;
}

} // namespace

FlowNodeInfoPanel::FlowNodeInfoPanel(QWidget *parent)
    : QFrame(parent)
{
    setObjectName(QStringLiteral("flowInfoPanel"));
    setMinimumWidth(220);
    setMaximumWidth(320);

    auto *outerLayout = new QVBoxLayout(this);
    outerLayout->setContentsMargins(8, 8, 8, 8);
    outerLayout->setSpacing(8);

    auto *header = new QLabel(QStringLiteral("模块信息"), this);
    header->setObjectName(QStringLiteral("flowSectionTitle"));
    outerLayout->addWidget(header);

    m_emptyLabel = new QLabel(QStringLiteral("选中画布上的模块以查看\n输入、输出与配置详情"), this);
    m_emptyLabel->setObjectName(QStringLiteral("flowInfoEmpty"));
    m_emptyLabel->setWordWrap(true);
    m_emptyLabel->setAlignment(Qt::AlignTop | Qt::AlignLeft);
    outerLayout->addWidget(m_emptyLabel);

    auto *scroll = new QScrollArea(this);
    scroll->setObjectName(QStringLiteral("flowInfoScroll"));
    scroll->setWidgetResizable(true);
    scroll->setFrameShape(QFrame::NoFrame);
    scroll->setHorizontalScrollBarPolicy(Qt::ScrollBarAlwaysOff);
    outerLayout->addWidget(scroll, 1);

    m_contentWidget = new QWidget(scroll);
    m_contentWidget->setObjectName(QStringLiteral("flowInfoContent"));
    scroll->setWidget(m_contentWidget);

    m_contentLayout = new QVBoxLayout(m_contentWidget);
    m_contentLayout->setContentsMargins(0, 0, 4, 0);
    m_contentLayout->setSpacing(10);

    m_lblTitle = new QLabel(m_contentWidget);
    m_lblTitle->setObjectName(QStringLiteral("flowInfoTitle"));
    m_lblTitle->setWordWrap(true);
    m_contentLayout->addWidget(m_lblTitle);

    m_lblType = new QLabel(m_contentWidget);
    m_lblType->setObjectName(QStringLiteral("flowInfoType"));
    m_lblType->setWordWrap(true);
    m_contentLayout->addWidget(m_lblType);

    m_lblDesc = new QLabel(m_contentWidget);
    m_lblDesc->setObjectName(QStringLiteral("flowInfoDesc"));
    m_lblDesc->setWordWrap(true);
    m_contentLayout->addWidget(m_lblDesc);

    m_lblStatus = new QLabel(m_contentWidget);
    m_lblStatus->setObjectName(QStringLiteral("flowInfoStatus"));
    m_lblStatus->setWordWrap(true);
    m_contentLayout->addWidget(m_lblStatus);

    m_contentLayout->addWidget(createSectionTitle(QStringLiteral("输入集合"), m_contentWidget));
    m_lblInputs = createSectionBody(m_contentWidget);
    m_contentLayout->addWidget(m_lblInputs);

    m_contentLayout->addWidget(createSectionTitle(QStringLiteral("输出集合"), m_contentWidget));
    m_lblOutputs = createSectionBody(m_contentWidget);
    m_contentLayout->addWidget(m_lblOutputs);

    m_contentLayout->addWidget(createSectionTitle(QStringLiteral("连线"), m_contentWidget));
    m_lblConnections = createSectionBody(m_contentWidget);
    m_contentLayout->addWidget(m_lblConnections);

    m_contentLayout->addWidget(createSectionTitle(QStringLiteral("配置"), m_contentWidget));
    m_lblConfig = createSectionBody(m_contentWidget);
    m_contentLayout->addWidget(m_lblConfig);

    m_contentLayout->addWidget(createSectionTitle(QStringLiteral("运行时"), m_contentWidget));
    m_lblRuntime = createSectionBody(m_contentWidget);
    m_contentLayout->addWidget(m_lblRuntime);

    m_contentLayout->addStretch();

    m_contentWidget->hide();

    connect(AppSettingsSignals::instance(), &AppSettingsSignals::motorCurrentAngleChanged, this,
            [this](const QString &portId, double) {
                if (!m_node)
                    return;
                const FlowNodeType type = m_node->nodeType();
                if (type != FlowNodeType::ConvertAngle && type != FlowNodeType::HomeAngle)
                    return;
                if (m_node->config().value(QStringLiteral("serialPortId")).toString() != portId)
                    return;
                refresh();
            });
}

QLabel *FlowNodeInfoPanel::createSectionTitle(const QString &text, QWidget *parent)
{
    auto *label = new QLabel(text, parent);
    label->setObjectName(QStringLiteral("flowInfoSectionTitle"));
    return label;
}

QLabel *FlowNodeInfoPanel::createSectionBody(QWidget *parent)
{
    auto *label = new QLabel(parent);
    label->setObjectName(QStringLiteral("flowInfoSectionBody"));
    label->setWordWrap(true);
    label->setTextFormat(Qt::RichText);
    label->setAlignment(Qt::AlignTop | Qt::AlignLeft);
    return label;
}

void FlowNodeInfoPanel::updateFromScene(FlowScene *scene)
{
    m_scene = scene;
    m_node = nullptr;

    if (!scene) {
        showEmpty();
        return;
    }

    QList<FlowNodeItem *> nodes;
    for (QGraphicsItem *item : scene->selectedItems()) {
        if (auto *node = dynamic_cast<FlowNodeItem *>(item))
            nodes.append(node);
    }

    if (nodes.isEmpty()) {
        showEmpty();
        return;
    }
    if (nodes.size() > 1) {
        showMultiple(nodes.size());
        return;
    }

    showNode(scene, nodes.first());
}

void FlowNodeInfoPanel::refresh()
{
    if (m_scene && m_node)
        showNode(m_scene, m_node);
    else
        updateFromScene(m_scene);
}

void FlowNodeInfoPanel::showEmpty()
{
    m_node = nullptr;
    m_emptyLabel->setText(QStringLiteral("选中画布上的模块以查看\n输入、输出与配置详情"));
    m_emptyLabel->show();
    m_contentWidget->hide();
}

void FlowNodeInfoPanel::showMultiple(int count)
{
    m_node = nullptr;
    m_emptyLabel->setText(QStringLiteral("已选中 %1 个模块\n请单选一个模块查看详情").arg(count));
    m_emptyLabel->show();
    m_contentWidget->hide();
}

void FlowNodeInfoPanel::showNode(FlowScene *scene, FlowNodeItem *node)
{
    if (!scene || !node) {
        showEmpty();
        return;
    }

    m_scene = scene;
    m_node = node;
    m_emptyLabel->hide();
    m_contentWidget->show();

    const FlowNodeType type = node->nodeType();
    m_lblTitle->setText(QStringLiteral("%1 %2").arg(flowNodeTypeIcon(type), node->title()));
    m_lblType->setText(QStringLiteral("%1 · %2")
                           .arg(flowNodeTypeName(type),
                                flowNodeCategoryName(flowNodeCategory(type))));
    m_lblDesc->setText(flowNodeTypeHint(type));

    const QColor stateColor = flowNodeRunStateColor(node->runState());
    m_lblStatus->setText(QStringLiteral("<span style='color:%1;'>状态: %2</span>  ·  耗时: %3")
                             .arg(stateColor.name(),
                                  flowNodeRunStateName(node->runState()),
                                  formatExecutionDurationMs(node->executionDurationMs())));

    const FlowNodePortContext ctx = buildPortContext(scene, node, m_flowId);
    const QJsonObject inputMap = buildNodeInputMap(type, node->config(), node->nodeId(), ctx);
    const QJsonObject outputMap = buildNodeOutputMap(type, node->config(), node->nodeId(), ctx);

    const bool running = node->runState() == FlowNodeRunState::Running;
    m_lblInputs->setText(formatPortMapHtml(inputMap, running ? QStringLiteral("正在收集…") : QStringLiteral("暂无输入")));
    m_lblOutputs->setText(formatPortMapHtml(outputMap,
                                            running ? QStringLiteral("正在执行…")
                                                    : (flowNodeProducesOutput(type) ? QStringLiteral("暂无输出")
                                                                                    : QStringLiteral("本模块无输出"))));

    m_lblConnections->setText(formatCategories(buildConnectionCategories(scene, node)));

    QVector<InfoCategory> configCategories;
    appendConfigDetails(node, &configCategories);
    m_lblConfig->setText(formatCategories(configCategories));

    QVector<InfoCategory> runtimeCategories;
    InfoCategory state;
    state.title = QStringLiteral("运行状态");
    state.lines.append(flowNodeRunStateName(node->runState()));
    runtimeCategories.append(state);

    InfoCategory ioSummary;
    ioSummary.title = QStringLiteral("集合统计");
    ioSummary.lines.append(QStringLiteral("输入项: %1").arg(inputMap.size()));
    ioSummary.lines.append(QStringLiteral("输出项: %1").arg(outputMap.size()));
    runtimeCategories.append(ioSummary);
    m_lblRuntime->setText(formatCategories(runtimeCategories));
}

void FlowNodeInfoPanel::setActiveFlowId(const QString &flowId)
{
    m_flowId = flowId;
}
