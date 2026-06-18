#include "FlowRunner.h"
#include "FlowNodeInputBinding.h"
#include "FlowNodePortMap.h"
#include "Settings/FlowStore.h"
#include "Settings/AppSettings.h"
#include "PlcClient/PlcClient.h"
#include "VisionClient/VisionClientManager.h"
#include "VisionClient/VisionClient.h"
#include "VisionClient/VisionVariableFetcher.h"
#include "VisionClient/ImagePathHelper.h"
#include "SerialClient/AngleConverter.h"
#include <QCoreApplication>
#include <QEventLoop>
#include <QDateTime>
#include <QDir>
#include <QJsonArray>
#include <QJsonDocument>
#include <QJsonObject>
#include <QSet>
#include <QThread>
#include <QtGlobal>
#include <algorithm>
#include <limits>

namespace {
constexpr int kVisionResponseTimeoutMs = 15000;
constexpr int kVisionMatResponseTimeoutMs = 60000;
constexpr int kVisionProcessCompleteTimeoutMs = 120000;
constexpr int kMaxFlowSteps = 1000;

bool parseBoolishValue(const QString &text, bool *ok)
{
    const QString t = text.trimmed().toLower();
    if (t == QStringLiteral("1") || t == QStringLiteral("true") || t == QStringLiteral("yes")
        || t == QStringLiteral("on") || t == QStringLiteral("是")) {
        if (ok)
            *ok = true;
        return true;
    }
    if (t == QStringLiteral("0") || t == QStringLiteral("false") || t == QStringLiteral("no")
        || t == QStringLiteral("off") || t == QStringLiteral("否")) {
        if (ok)
            *ok = true;
        return false;
    }
    if (ok)
        *ok = false;
    return false;
}

bool compareBranchValues(const QString &actualRaw, const QString &expectedRaw, const QString &op)
{
    const QString actual = actualRaw.trimmed();
    const QString expected = expectedRaw.trimmed();

    bool actualBoolOk = false;
    bool expectedBoolOk = false;
    const bool actualBool = parseBoolishValue(actual, &actualBoolOk);
    const bool expectedBool = parseBoolishValue(expected, &expectedBoolOk);
    if (actualBoolOk && expectedBoolOk) {
        if (op == QStringLiteral("=="))
            return actualBool == expectedBool;
        if (op == QStringLiteral("!="))
            return actualBool != expectedBool;
        if (op == QStringLiteral(">"))
            return actualBool && !expectedBool;
        if (op == QStringLiteral("<"))
            return !actualBool && expectedBool;
        return false;
    }

    if (op == QStringLiteral("==")) {
        if (actual.compare(expected, Qt::CaseInsensitive) == 0)
            return true;
        bool okActual = false;
        bool okExpected = false;
        const double actualNum = actual.toDouble(&okActual);
        const double expectedNum = expected.toDouble(&okExpected);
        return okActual && okExpected && qAbs(actualNum - expectedNum) < 1e-9;
    }
    if (op == QStringLiteral("!=")) {
        if (actual.compare(expected, Qt::CaseInsensitive) == 0)
            return false;
        bool okActual = false;
        bool okExpected = false;
        const double actualNum = actual.toDouble(&okActual);
        const double expectedNum = expected.toDouble(&okExpected);
        if (okActual && okExpected)
            return qAbs(actualNum - expectedNum) >= 1e-9;
        return true;
    }

    bool okActual = false;
    bool okExpected = false;
    const double actualNum = actual.toDouble(&okActual);
    const double expectedNum = expected.toDouble(&okExpected);
    if (okActual && okExpected) {
        if (op == QStringLiteral(">"))
            return actualNum > expectedNum;
        if (op == QStringLiteral("<"))
            return actualNum < expectedNum;
    }
    return false;
}

void normalizeLegacyBranchNext(FlowGraphNode &node)
{
    const int rowCount = node.config.value(QStringLiteral("branches")).toArray().size();
    if (rowCount <= 0 || node.branchNext.isEmpty())
        return;

    QList<int> keys = node.branchNext.keys();
    std::sort(keys.begin(), keys.end());
    if (keys.first() != 1 || keys.last() != rowCount || keys.size() != rowCount)
        return;

    for (int i = 0; i < keys.size(); ++i) {
        if (keys.at(i) != i + 1)
            return;
    }

    QHash<int, QString> fixed;
    for (int key : keys)
        fixed.insert(key - 1, node.branchNext.value(key));
    node.branchNext = fixed;
}

}

FlowRunner::FlowRunner(QObject *parent)
    : QObject(parent)
    , m_activeVisionClient(nullptr)
    , m_running(false)
    , m_singleNodeMode(false)
    , m_awaitingVisionProcessComplete(false)
    , m_waitKind(WaitKind::None)
    , m_pendingWindowIndex(0)
{
    m_delayTimer.setSingleShot(true);
    m_responseTimer.setSingleShot(true);
    connect(&m_delayTimer, &QTimer::timeout, this, &FlowRunner::onDelayTimeout);
    connect(&m_responseTimer, &QTimer::timeout, this, &FlowRunner::onResponseTimeout);
}

bool FlowRunner::isRunning() const
{
    return m_running;
}

bool FlowRunner::isSingleNodeMode() const
{
    return m_singleNodeMode;
}

QString FlowRunner::runningFlowId() const
{
    return m_flowId;
}

void FlowRunner::clearFlowSession()
{
    m_context.clear();
    m_matCache.clear();
    m_matVarCache.clear();
}

void FlowRunner::resetAsyncWaitState()
{
    m_delayTimer.stop();
    stopResponseTimeout();
    m_waitKind = WaitKind::None;
    m_activeVisionClient = nullptr;
    m_pendingRequestId.clear();
    m_pendingSavePath.clear();
    m_awaitingVisionProcessComplete = false;
}

void FlowRunner::handleVisionProcessStatusUpdate(const QJsonObject &response)
{
    const QJsonObject status = response.value(QStringLiteral("status")).toObject();
    const QString execState = status.value(QStringLiteral("execution_state")).toString().trimmed().toLower();

    if (execState == QStringLiteral("completed")) {
        m_awaitingVisionProcessComplete = false;
        m_waitKind = WaitKind::None;
        m_activeVisionClient = nullptr;
        stopResponseTimeout();
        m_context.insert(QStringLiteral("visionProcessResult_") + m_currentNodeId,
                         QStringLiteral("completed"));
        m_context.insert(QStringLiteral("lastVisionResult"), QStringLiteral("completed"));
        emit logMessage(QStringLiteral("视觉处理: 执行完成 (execution_state=completed)"),
                        QStringLiteral("SUCCESS"));
        scheduleCompleteNode(true);
        return;
    }

    if (execState == QStringLiteral("error")) {
        m_awaitingVisionProcessComplete = false;
        m_waitKind = WaitKind::None;
        m_activeVisionClient = nullptr;
        stopResponseTimeout();
        emit logMessage(QStringLiteral("视觉处理: 执行出错 (execution_state=error)"),
                        QStringLiteral("ERROR"));
        scheduleCompleteNode(false);
        return;
    }

    startResponseTimeout(kVisionProcessCompleteTimeoutMs);
}

void FlowRunner::acknowledgeVisionResponse()
{
    m_pendingRequestId.clear();
    stopResponseTimeout();
}

int FlowRunner::visionReadTimeoutMs(const FlowGraphNode &node, WaitKind kind) const
{
    if (kind == WaitKind::VisionRead && node.type == FlowNodeType::ReadImage)
        return kVisionMatResponseTimeoutMs;
    if (kind == WaitKind::VisionRead
        && VisionVariableFetcher::isMatLikeType(node.config.value(QStringLiteral("valueType")).toString())) {
        return kVisionMatResponseTimeoutMs;
    }
    if (kind == WaitKind::DisplayView || kind == WaitKind::SaveImage)
        return kVisionMatResponseTimeoutMs;
    return kVisionResponseTimeoutMs;
}

void FlowRunner::restorePreservedOutputs(const QHash<QString, QJsonObject> &preservedOutputs)
{
    for (auto it = preservedOutputs.constBegin(); it != preservedOutputs.constEnd(); ++it) {
        const QJsonObject &outputs = it.value();
        setNodeOutputs(it.key(), outputs);

        if (outputs.contains(QStringLiteral("value"))) {
            const QString value = outputs.value(QStringLiteral("value")).toString();
            const QString varName = outputs.value(QStringLiteral("varName")).toString();
            if (!varName.isEmpty())
                m_context.insert(QStringLiteral("vision_") + varName, value);
            const QString variableId = outputs.value(QStringLiteral("variableId")).toString();
            if (!variableId.isEmpty())
                m_context.insert(QStringLiteral("plc_") + variableId, value);
        }
    }
}

QVariant FlowRunner::contextValue(const QString &key) const
{
    return m_context.value(key);
}

QJsonObject FlowRunner::nodeOutputs(const QString &nodeId) const
{
    return m_context.value(QStringLiteral("nodeOut_") + nodeId).toJsonObject();
}

QJsonObject FlowRunner::nodeInputs(const QString &nodeId) const
{
    return m_context.value(QStringLiteral("nodeIn_") + nodeId).toJsonObject();
}

QString FlowRunner::nodeOutputString(const QString &nodeId, const QString &key) const
{
    const QJsonObject outputs = nodeOutputs(nodeId);
    if (outputs.contains(key))
        return outputs.value(key).toVariant().toString();
    const QString outKey = QStringLiteral("out_") + nodeId;
    if (key == QStringLiteral("value") && m_context.contains(outKey))
        return m_context.value(outKey).toString();
    return QString();
}

void FlowRunner::setNodeOutputs(const QString &nodeId, const QJsonObject &outputs)
{
    if (nodeId.isEmpty() || outputs.isEmpty())
        return;

    m_context.insert(QStringLiteral("nodeOut_") + nodeId, outputs);
    const QJsonValue primary = outputs.value(QStringLiteral("value"));
    if (primary.isString()) {
        m_context.insert(QStringLiteral("out_") + nodeId, primary.toString());
    } else if (!primary.isUndefined() && !primary.isNull()) {
        m_context.insert(QStringLiteral("out_") + nodeId, primary.toVariant());
    }
}

void FlowRunner::setNodeInputs(const QString &nodeId, const QJsonObject &inputs)
{
    if (nodeId.isEmpty() || inputs.isEmpty())
        return;
    m_context.insert(QStringLiteral("nodeIn_") + nodeId, inputs);
}

void FlowRunner::runFlow(const QString &flowId, const QString &flowName)
{
    if (m_running) {
        emit logMessage(QStringLiteral("流程正在运行，忽略新的触发请求"), QStringLiteral("WARNING"));
        return;
    }

    m_flowId = flowId;
    m_flowName = flowName.isEmpty() ? FlowStore::flowNameById(flowId) : flowName;
    resetAsyncWaitState();
    clearFlowSession();
    m_singleNodeMode = false;
    m_singleNodeTitle.clear();

    if (!loadFlowGraph(flowId)) {
        emit logMessage(QStringLiteral("流程加载失败: %1").arg(m_flowName), QStringLiteral("ERROR"));
        return;
    }

    startLoadedFlow();
}

void FlowRunner::runFlowFromData(const QString &flowId, const QString &flowName, const QByteArray &data,
                                 const QString &preferredStartNodeId)
{
    if (m_running) {
        emit logMessage(QStringLiteral("流程正在运行，忽略新的运行请求"), QStringLiteral("WARNING"));
        return;
    }

    m_flowId = flowId;
    m_flowName = flowName;
    resetAsyncWaitState();
    clearFlowSession();
    m_singleNodeMode = false;
    m_singleNodeTitle.clear();

    if (!loadFlowGraphFromData(data)) {
        emit logMessage(QStringLiteral("流程加载失败: %1").arg(m_flowName), QStringLiteral("ERROR"));
        return;
    }

    startLoadedFlow(preferredStartNodeId);
}

void FlowRunner::runSingleNode(const QString &nodeId, FlowNodeType type, const QString &title,
                               const QJsonObject &config, const QByteArray &flowData,
                               const QHash<QString, QJsonObject> &preservedOutputs)
{
    if (m_running) {
        emit logMessage(QStringLiteral("流程正在运行，忽略单节点运行请求"), QStringLiteral("WARNING"));
        return;
    }

    m_delayTimer.stop();
    resetAsyncWaitState();

    m_flowId.clear();
    m_flowName = QStringLiteral("单节点调试");
    m_context.clear();
    restorePreservedOutputs(preservedOutputs);
    m_singleNodeMode = true;

    if (!flowData.isEmpty()) {
        if (!loadFlowGraphFromData(flowData)) {
            m_singleNodeMode = false;
            m_context.clear();
            restorePreservedOutputs(preservedOutputs);
            emit logMessage(QStringLiteral("单节点运行失败: 流程数据无效"), QStringLiteral("ERROR"));
            return;
        }
    } else {
        m_nodes.clear();
        m_predecessors.clear();
    }

    if (!m_nodes.contains(nodeId)) {
        FlowGraphNode node;
        node.id = nodeId;
        node.type = type;
        m_nodes.insert(nodeId, node);
    }

    FlowGraphNode &node = m_nodes[nodeId];
    node.type = type;
    node.title = title.isEmpty() ? flowNodeTypeName(type) : title;
    node.config = config;
    m_singleNodeTitle = node.title;

    m_running = true;
    m_waitKind = WaitKind::None;
    m_activeVisionClient = nullptr;
    m_pendingRequestId.clear();
    m_nodeStepCount = 0;
    m_currentNodeId = nodeId;
    emit flowStarted(m_flowId, m_flowName);
    emit logMessage(QStringLiteral("单节点运行: %1").arg(node.title), QStringLiteral("INFO"));
    runCurrentNode();
}

bool FlowRunner::loadFlowGraph(const QString &flowId)
{
    return loadFlowGraphFromData(FlowStore::loadFlowData(flowId));
}

bool FlowRunner::loadFlowGraphFromData(const QByteArray &data)
{
    m_nodes.clear();
    m_predecessors.clear();

    if (data.isEmpty())
        return false;

    const QJsonObject root = QJsonDocument::fromJson(data).object();
    const QJsonArray nodeArray = root.value(QStringLiteral("nodes")).toArray();
    const QJsonArray connArray = root.value(QStringLiteral("connections")).toArray();

    QHash<QString, double> nodePosY;
    for (const QJsonValue &value : nodeArray) {
        const QJsonObject obj = value.toObject();
        FlowGraphNode node;
        node.id = obj.value(QStringLiteral("id")).toString();
        node.type = static_cast<FlowNodeType>(obj.value(QStringLiteral("type")).toInt());
        node.title = obj.value(QStringLiteral("title")).toString();
        node.config = obj.value(QStringLiteral("config")).toObject();
        node.posY = obj.value(QStringLiteral("y")).toDouble();
        if (node.id.isEmpty())
            continue;
        if (node.type == FlowNodeType::Start || node.type == FlowNodeType::End
            || node.type == FlowNodeType::Condition)
            continue;
        m_nodes.insert(node.id, node);
        nodePosY.insert(node.id, node.posY);
    }

    QSet<QString> legacySkipIds;
    for (const QJsonValue &value : nodeArray) {
        const QJsonObject obj = value.toObject();
        const FlowNodeType type = static_cast<FlowNodeType>(obj.value(QStringLiteral("type")).toInt());
        if (type == FlowNodeType::Start || type == FlowNodeType::End
            || type == FlowNodeType::Condition)
            legacySkipIds.insert(obj.value(QStringLiteral("id")).toString());
    }

    struct PendingConn {
        QString from;
        QString to;
        double toY;
        int branchIndex;
    };
    QVector<PendingConn> pending;
    for (const QJsonValue &value : connArray) {
        const QJsonObject obj = value.toObject();
        const QString from = obj.value(QStringLiteral("from")).toString();
        const QString to = obj.value(QStringLiteral("to")).toString();
        if (legacySkipIds.contains(from) || legacySkipIds.contains(to))
            continue;
        if (!m_nodes.contains(from) || !m_nodes.contains(to))
            continue;
        pending.append({from, to, nodePosY.value(to), obj.value(QStringLiteral("branchIndex")).toInt(-1)});
    }

    std::sort(pending.begin(), pending.end(), [](const PendingConn &a, const PendingConn &b) {
        return a.toY < b.toY;
    });

    QSet<QString> nodesWithIncoming;
    QHash<QString, int> branchAutoIndex;
    for (const PendingConn &conn : pending) {
        FlowGraphNode &fromNode = m_nodes[conn.from];
        if (!m_predecessors[conn.to].contains(conn.from))
            m_predecessors[conn.to].append(conn.from);
        if (fromNode.type == FlowNodeType::Branch) {
            int branchIndex = conn.branchIndex;
            if (branchIndex < 0)
                branchIndex = branchAutoIndex.value(conn.from, 0);
            branchAutoIndex.insert(conn.from, branchIndex + 1);
            fromNode.branchNext.insert(branchIndex, conn.to);
            nodesWithIncoming.insert(conn.to);
            continue;
        }

        if (!fromNode.nextIds.isEmpty())
            continue;
        if (nodesWithIncoming.contains(conn.to))
            continue;
        fromNode.nextIds.append(conn.to);
        nodesWithIncoming.insert(conn.to);
    }

    for (auto it = m_nodes.begin(); it != m_nodes.end(); ++it) {
        if (it.value().type == FlowNodeType::Branch)
            it.value().nextIds.clear();
    }

    for (auto it = m_nodes.begin(); it != m_nodes.end(); ++it) {
        if (it.value().type == FlowNodeType::Branch)
            normalizeLegacyBranchNext(it.value());
    }

    return !m_nodes.isEmpty();
}

bool FlowRunner::startLoadedFlow(const QString &preferredStartNodeId)
{
    const QVector<QString> allEntries = findAllEntryNodeIds();
    QString entryNodeId;
    if (!preferredStartNodeId.isEmpty()) {
        entryNodeId = findComponentEntryNodeId(preferredStartNodeId);
        if (entryNodeId.isEmpty()) {
            emit logMessage(QStringLiteral("流程「%1」无法定位选中模块所在链路").arg(m_flowName),
                            QStringLiteral("ERROR"));
            return false;
        }
    } else if (allEntries.size() == 1) {
        entryNodeId = allEntries.first();
    } else if (allEntries.isEmpty()) {
        entryNodeId = QString();
    } else {
        emit logMessage(QStringLiteral("流程「%1」存在 %2 条独立链路，请选中起始模块后再运行")
                            .arg(m_flowName)
                            .arg(allEntries.size()),
                        QStringLiteral("ERROR"));
        return false;
    }

    if (entryNodeId.isEmpty()) {
        emit logMessage(QStringLiteral("流程「%1」缺少入口模块（请添加无上游连线的起始模块）").arg(m_flowName),
                        QStringLiteral("ERROR"));
        return false;
    }

    m_running = true;
    m_waitKind = WaitKind::None;
    m_activeVisionClient = nullptr;
    m_pendingRequestId.clear();
    m_nodeStepCount = 0;
    m_currentNodeId = resolveRunnableNodeId(entryNodeId);
    if (m_currentNodeId.isEmpty()) {
        emit logMessage(QStringLiteral("流程「%1」没有可运行的启用模块").arg(m_flowName), QStringLiteral("ERROR"));
        m_running = false;
        return false;
    }
    emit flowStarted(m_flowId, m_flowName);
    emit logMessage(QStringLiteral("开始运行流程「%1」，入口: %2")
                        .arg(m_flowName, m_nodes.value(m_currentNodeId).title),
                    QStringLiteral("INFO"));
    runCurrentNode();
    return true;
}

QString FlowRunner::findComponentEntryNodeId(const QString &nodeId) const
{
    if (nodeId.isEmpty() || !m_nodes.contains(nodeId))
        return QString();

    QString current = nodeId;
    QSet<QString> visited;
    while (!current.isEmpty()) {
        if (visited.contains(current))
            return QString();
        visited.insert(current);

        QString upstream;
        double upstreamY = std::numeric_limits<double>::max();
        for (const QString &pred : m_predecessors.value(current)) {
            if (!m_nodes.contains(pred))
                continue;
            const double y = m_nodes.value(pred).posY;
            if (y < upstreamY) {
                upstreamY = y;
                upstream = pred;
            }
        }
        if (upstream.isEmpty())
            return resolveRunnableNodeId(current);
        current = upstream;
    }
    return QString();
}

QVector<QString> FlowRunner::findAllEntryNodeIds() const
{
    QSet<QString> incoming;
    for (auto it = m_nodes.constBegin(); it != m_nodes.constEnd(); ++it) {
        const FlowGraphNode &node = it.value();
        for (const QString &nextId : node.nextIds)
            incoming.insert(nextId);
        for (const QString &nextId : node.branchNext)
            incoming.insert(nextId);
    }

    QVector<QPair<double, QString>> entries;
    for (auto it = m_nodes.constBegin(); it != m_nodes.constEnd(); ++it) {
        if (incoming.contains(it.key()))
            continue;
        if (!isNodeEnabled(it.value()))
            continue;
        entries.append(qMakePair(it.value().posY, it.key()));
    }

    std::sort(entries.begin(), entries.end(), [](const QPair<double, QString> &a, const QPair<double, QString> &b) {
        return a.first < b.first;
    });

    QVector<QString> result;
    result.reserve(entries.size());
    for (const QPair<double, QString> &entry : entries)
        result.append(entry.second);
    return result;
}

QString FlowRunner::findFlowEntryNodeId(const QString &preferredStartNodeId) const
{
    if (!preferredStartNodeId.isEmpty()) {
        const QString entry = findComponentEntryNodeId(preferredStartNodeId);
        if (!entry.isEmpty())
            return entry;
    }

    const QVector<QString> entries = findAllEntryNodeIds();
    if (entries.isEmpty())
        return QString();
    return entries.first();
}

bool FlowRunner::isNodeEnabled(const FlowGraphNode &node) const
{
    return node.config.value(QStringLiteral("enabled")).toBool(true);
}

QString FlowRunner::resolveRunnableNodeId(const QString &nodeId) const
{
    if (nodeId.isEmpty())
        return QString();

    QSet<QString> visited;
    QString candidate = nodeId;
    while (!candidate.isEmpty()) {
        if (visited.contains(candidate))
            return QString();
        visited.insert(candidate);

        const FlowGraphNode node = m_nodes.value(candidate);
        if (node.id.isEmpty())
            return QString();
        if (isNodeEnabled(node))
            return candidate;
        candidate = nextNodeId(candidate);
    }
    return QString();
}

QString FlowRunner::resolveNextRunnableNodeId(const QString &fromNodeId) const
{
    return resolveRunnableNodeId(nextNodeId(fromNodeId));
}

void FlowRunner::skipDisabledNode(const FlowGraphNode &node)
{
    emit logMessage(QStringLiteral("跳过已禁用模块: %1").arg(node.title), QStringLiteral("WARNING"));
    emitNodeFinished(node.id, true);

    if (m_singleNodeMode) {
        finishFlow(true);
        return;
    }

    const QString nextId = resolveNextRunnableNodeId(m_currentNodeId);
    if (nextId.isEmpty()) {
        finishFlow(true);
        return;
    }

    m_currentNodeId = nextId;
    runCurrentNode();
}

void FlowRunner::runCurrentNode()
{
    if (!m_running || m_currentNodeId.isEmpty())
        return;
    if (m_waitKind != WaitKind::None)
        return;

    const FlowGraphNode node = m_nodes.value(m_currentNodeId);
    if (node.id.isEmpty()) {
        finishFlow(false);
        return;
    }

    if (!isNodeEnabled(node) && !m_singleNodeMode) {
        skipDisabledNode(node);
        return;
    }

    emit nodeStarted(node.id, node.title);
    m_nodeStartMs.insert(node.id, QDateTime::currentMSecsSinceEpoch());
    setNodeInputs(node.id, collectRunnerNodeInputs(node, m_nodes, m_predecessors, m_context));
    emit logMessage(QStringLiteral("运行节点: %1").arg(node.title), QStringLiteral("INFO"));

    switch (node.type) {
    case FlowNodeType::ReadPlc: {
        const QString variableId = node.config.value(QStringLiteral("variableId")).toString();
        const PlcVariableEntry entry = findPlcVariable(variableId);
        if (entry.id.isEmpty()) {
            emit logMessage(QStringLiteral("读 PLC 失败: 未配置变量"), QStringLiteral("ERROR"));
            completeNode(false);
            break;
        }
        QString value;
        QString errorMessage;
        if (!PlcClient::instance()->readVariable(entry, &value, &errorMessage)) {
            emit logMessage(QStringLiteral("读 PLC 失败: %1").arg(errorMessage), QStringLiteral("ERROR"));
            completeNode(false);
            break;
        }
        m_context.insert(QStringLiteral("lastPlcValue"), value);
        m_context.insert(QStringLiteral("plc_") + entry.id, value);
        emit logMessage(QStringLiteral("读 PLC %1 = %2").arg(entry.name, value), QStringLiteral("SUCCESS"));
        completeNode(true);
        break;
    }
    case FlowNodeType::WritePlc: {
        const QString variableId = node.config.value(QStringLiteral("variableId")).toString();
        bool valueOk = false;
        QString valueError;
        const QString writeValue = resolveInputBindingValue(
            node.config, QStringLiteral("value"), FlowPortValueType::String, node.id, m_nodes,
            m_predecessors, m_context, &valueOk, &valueError);
        const PlcVariableEntry entry = findPlcVariable(variableId);
        if (entry.id.isEmpty()) {
            emit logMessage(QStringLiteral("写 PLC 失败: 未配置变量"), QStringLiteral("ERROR"));
            completeNode(false);
            break;
        }
        if (!valueOk) {
            emit logMessage(QStringLiteral("写 PLC 失败: %1").arg(valueError), QStringLiteral("ERROR"));
            completeNode(false);
            break;
        }
        QString errorMessage;
        if (!PlcClient::instance()->writeVariable(entry, writeValue, &errorMessage)) {
            emit logMessage(QStringLiteral("写 PLC 失败: %1").arg(errorMessage), QStringLiteral("ERROR"));
            completeNode(false);
            break;
        }
        m_context.insert(QStringLiteral("lastPlcWriteValue"), writeValue);
        emit logMessage(QStringLiteral("写 PLC %1 = %2").arg(entry.name, writeValue), QStringLiteral("SUCCESS"));
        completeNode(true);
        break;
    }
    case FlowNodeType::ReadImage: {
        const VisionServerEntry server = resolveVisionServer(node.config.value(QStringLiteral("serverId")).toString());
        if (server.id.isEmpty()) {
            emit logMessage(QStringLiteral("读图像失败: 未配置视觉服务器"), QStringLiteral("ERROR"));
            completeNode(false);
            break;
        }

        QString errorMessage;
        if (!ensureRunnerConnected(server, &errorMessage)) {
            emit logMessage(QStringLiteral("读图像失败: %1").arg(errorMessage), QStringLiteral("ERROR"));
            completeNode(false);
            break;
        }

        const QString varName = node.config.value(QStringLiteral("varName")).toString(QStringLiteral("image"));
        QJsonObject params;
        params[QStringLiteral("var_name")] = varName;
        if (!sendVisionCommand(WaitKind::VisionRead, QStringLiteral("read_var"), params, &errorMessage,
                               visionReadTimeoutMs(node, WaitKind::VisionRead))) {
            emit logMessage(QStringLiteral("读图像失败: %1").arg(errorMessage), QStringLiteral("ERROR"));
            completeNode(false);
            break;
        }
        break;
    }
    case FlowNodeType::VisionProcess: {
        const VisionServerEntry server = resolveVisionServer(node.config.value(QStringLiteral("serverId")).toString());
        if (server.id.isEmpty()) {
            emit logMessage(QStringLiteral("视觉处理失败: 请选择视觉服务器"), QStringLiteral("ERROR"));
            completeNode(false);
            break;
        }

        QString errorMessage;
        if (!ensureRunnerConnected(server, &errorMessage)) {
            emit logMessage(QStringLiteral("视觉处理失败: %1").arg(errorMessage), QStringLiteral("ERROR"));
            completeNode(false);
            break;
        }

        if (!sendVisionCommand(WaitKind::VisionProcess, QStringLiteral("run_once"), QJsonObject(),
                               &errorMessage)) {
            emit logMessage(QStringLiteral("视觉处理失败: %1").arg(errorMessage), QStringLiteral("ERROR"));
            completeNode(false);
            break;
        }

        emit logMessage(QStringLiteral("视觉处理: 向 %1 发送单次运行").arg(server.displayText()),
                        QStringLiteral("INFO"));
        break;
    }
    case FlowNodeType::Delay: {
        bool delayOk = false;
        QString delayError;
        const QString delayText = resolveInputBindingValue(
            node.config, QStringLiteral("delayMs"), FlowPortValueType::Int, node.id, m_nodes,
            m_predecessors, m_context, &delayOk, &delayError);
        if (!delayOk) {
            emit logMessage(QStringLiteral("延时失败: %1").arg(delayError), QStringLiteral("ERROR"));
            completeNode(false);
            break;
        }
        const int delayMs = delayText.toInt();
        m_waitKind = WaitKind::Delay;
        m_delayTimer.start(qMax(0, delayMs));
        break;
    }
    case FlowNodeType::Branch: {
        if (!m_singleNodeMode)
            prepareBranchInputs(node, nullptr);

        const BranchMatchResult match = resolveBranchMatch(node);
        if (m_singleNodeMode) {
            if (!match.matched) {
                emit logMessage(QStringLiteral("单节点调试: 无满足的分支条件"), QStringLiteral("WARNING"));
            } else if (match.targetId.isEmpty()) {
                emit logMessage(QStringLiteral("单节点调试: 分支「%1」命中，但连线 %2 未连接子节点")
                                    .arg(match.branchName)
                                    .arg(match.branchIndex + 1),
                                QStringLiteral("WARNING"));
            } else {
                emit logMessage(QStringLiteral("单节点调试: 分支「%1」命中 → 连线 %2「%3」")
                                    .arg(match.branchName)
                                    .arg(match.branchIndex + 1)
                                    .arg(m_nodes.value(match.targetId).title),
                                QStringLiteral("INFO"));
            }
            if (match.matched) {
                QJsonObject branchOutputs;
                branchOutputs[QStringLiteral("value")] = QString::number(match.branchIndex + 1);
                branchOutputs[QStringLiteral("branchIndex")] = match.branchIndex;
                branchOutputs[QStringLiteral("branchName")] = match.branchName;
                setNodeOutputs(node.id, branchOutputs);
            }
            completeNode(true);
            break;
        }

        if (!match.matched) {
            emit logMessage(QStringLiteral("分支: 无满足条件（最近输入值: %1）")
                                .arg(m_context.value(QStringLiteral("lastVisionVarValue"))
                                         .toString()
                                         .isEmpty()
                                     ? m_context.value(QStringLiteral("lastPlcValue")).toString()
                                     : m_context.value(QStringLiteral("lastVisionVarValue")).toString()),
                            QStringLiteral("WARNING"));
            completeNode(false);
            break;
        }

        if (match.targetId.isEmpty()) {
            emit logMessage(QStringLiteral("分支: 第 %1 行命中，但连线 %1 未连接到子节点")
                                .arg(match.branchIndex + 1),
                            QStringLiteral("ERROR"));
            completeNode(false);
            break;
        }

        {
            QJsonObject branchOutputs;
            branchOutputs[QStringLiteral("value")] = QString::number(match.branchIndex + 1);
            branchOutputs[QStringLiteral("branchIndex")] = match.branchIndex;
            branchOutputs[QStringLiteral("branchName")] = match.branchName;
            setNodeOutputs(node.id, branchOutputs);
        }
        emitNodeFinished(node.id, true);
        runBranchTarget(match);
        break;
    }
    case FlowNodeType::DisplayView: {
        m_pendingWindowIndex = node.config.value(QStringLiteral("windowIndex")).toInt(0);

        const QString sourceNodeId = resolveMatSourceNodeId(node);
        if (sourceNodeId.isEmpty()) {
            emit logMessage(QStringLiteral("显示界面失败: 未选择 mat 来源"), QStringLiteral("ERROR"));
            completeNode(false);
            break;
        }

        const FlowGraphNode sourceNode = m_nodes.value(sourceNodeId);
        const QString sourceTitle = sourceNode.title.isEmpty() ? sourceNodeId.left(8) : sourceNode.title;

        const QByteArray imageData = cachedMatImage(sourceNodeId);
        if (!imageData.isEmpty()) {
            QString varName = m_matVarCache.value(sourceNodeId);
            if (varName.isEmpty())
                varName = m_context.value(QStringLiteral("matVar_") + sourceNodeId).toString();
            m_context.insert(QStringLiteral("displayValue_") + node.id,
                             varName.isEmpty() ? QStringLiteral("mat") : varName);
            emitDisplayViewImage(m_pendingWindowIndex, imageData, varName, node);
            emit logMessage(QStringLiteral("显示界面: 窗口 %1 显示 %2（来自 %3 缓存 mat）")
                                .arg(m_pendingWindowIndex + 1)
                                .arg(varName.isEmpty() ? QStringLiteral("mat") : varName, sourceTitle),
                            QStringLiteral("SUCCESS"));
            completeNode(true);
            break;
        }

        QString varName;
        QString serverId;
        if (!matSourceConfig(sourceNodeId, &varName, &serverId)) {
            emit logMessage(QStringLiteral("显示界面失败: mat 来源无效或未配置 mat 变量"), QStringLiteral("ERROR"));
            completeNode(false);
            break;
        }

        const VisionServerEntry server = resolveVisionServer(serverId);
        if (server.id.isEmpty()) {
            emit logMessage(QStringLiteral("显示界面失败: 上游视觉服务器无效"), QStringLiteral("ERROR"));
            completeNode(false);
            break;
        }

        QString errorMessage;
        if (!ensureRunnerConnected(server, &errorMessage)) {
            emit logMessage(QStringLiteral("显示界面失败: %1").arg(errorMessage), QStringLiteral("ERROR"));
            completeNode(false);
            break;
        }

        QJsonObject params;
        params[QStringLiteral("var_name")] = varName;
        if (!sendVisionCommand(WaitKind::DisplayView, QStringLiteral("read_var"), params, &errorMessage,
                               visionReadTimeoutMs(node, WaitKind::DisplayView))) {
            emit logMessage(QStringLiteral("显示界面失败: %1").arg(errorMessage), QStringLiteral("ERROR"));
            completeNode(false);
            break;
        }

        emit logMessage(QStringLiteral("显示界面: 从 %1 读取 mat(%2)").arg(sourceTitle, varName),
                        QStringLiteral("INFO"));
        break;
    }
    case FlowNodeType::ReadVisionVar: {
        const VisionServerEntry server = resolveVisionServer(node.config.value(QStringLiteral("serverId")).toString());
        if (server.id.isEmpty()) {
            emit logMessage(QStringLiteral("读视觉变量失败: 未配置视觉服务器"), QStringLiteral("ERROR"));
            completeNode(false);
            break;
        }

        const QString varName = node.config.value(QStringLiteral("varName")).toString();
        if (varName.isEmpty()) {
            emit logMessage(QStringLiteral("读视觉变量失败: 未配置变量名"), QStringLiteral("ERROR"));
            completeNode(false);
            break;
        }

        QString errorMessage;
        if (!ensureRunnerConnected(server, &errorMessage)) {
            emit logMessage(QStringLiteral("读视觉变量失败: %1").arg(errorMessage), QStringLiteral("ERROR"));
            completeNode(false);
            break;
        }

        QJsonObject params;
        params[QStringLiteral("var_name")] = varName;
        const QString valueType = node.config.value(QStringLiteral("valueType")).toString();
        if (!valueType.isEmpty())
            params[QStringLiteral("type")] = valueType;
        if (!sendVisionCommand(WaitKind::VisionRead, QStringLiteral("read_var"), params, &errorMessage,
                               visionReadTimeoutMs(node, WaitKind::VisionRead))) {
            emit logMessage(QStringLiteral("读视觉变量失败: %1").arg(errorMessage), QStringLiteral("ERROR"));
            completeNode(false);
            break;
        }
        break;
    }
    case FlowNodeType::WriteVisionVar: {
        const VisionServerEntry server = resolveVisionServer(node.config.value(QStringLiteral("serverId")).toString());
        if (server.id.isEmpty()) {
            emit logMessage(QStringLiteral("写视觉变量失败: 未配置视觉服务器"), QStringLiteral("ERROR"));
            completeNode(false);
            break;
        }

        const QString varName = node.config.value(QStringLiteral("varName")).toString();
        bool valueOk = false;
        QString valueError;
        const QString writeValue = resolveInputBindingValue(
            node.config, QStringLiteral("value"), FlowPortValueType::String, node.id, m_nodes,
            m_predecessors, m_context, &valueOk, &valueError);
        if (varName.isEmpty()) {
            emit logMessage(QStringLiteral("写视觉变量失败: 未配置变量名"), QStringLiteral("ERROR"));
            completeNode(false);
            break;
        }
        if (!valueOk) {
            emit logMessage(QStringLiteral("写视觉变量失败: %1").arg(valueError), QStringLiteral("ERROR"));
            completeNode(false);
            break;
        }

        QString errorMessage;
        if (!ensureRunnerConnected(server, &errorMessage)) {
            emit logMessage(QStringLiteral("写视觉变量失败: %1").arg(errorMessage), QStringLiteral("ERROR"));
            completeNode(false);
            break;
        }

        QJsonObject params;
        params[QStringLiteral("var_name")] = varName;
        params[QStringLiteral("var_value")] = writeValue;
        const QString valueType = node.config.value(QStringLiteral("valueType")).toString();
        if (!valueType.isEmpty())
            params[QStringLiteral("type")] = valueType;

        if (!sendVisionCommand(WaitKind::VisionWrite, QStringLiteral("write_var"), params, &errorMessage)) {
            emit logMessage(QStringLiteral("写视觉变量失败: %1").arg(errorMessage), QStringLiteral("ERROR"));
            completeNode(false);
            break;
        }
        break;
    }
    case FlowNodeType::ConvertAngle: {
        const QString sourceId = node.config.value(QStringLiteral("sourceNodeId")).toString().trimmed();
        bool inputOk = false;
        const QString inputText = resolveAngleInput(node, &inputOk);
        if (!inputOk) {
            emit logMessage(QStringLiteral("转角度失败: 无法获取输入角度，请配置固定角度或连接上游节点"),
                            QStringLiteral("ERROR"));
            completeNode(false);
            break;
        }
        if (!sourceId.isEmpty()) {
            const QString outKey = QStringLiteral("out_") + sourceId;
            const bool hasUpstream = m_context.contains(outKey)
                                     && !m_context.value(outKey).toString().trimmed().isEmpty();
            if (!hasUpstream) {
                emit logMessage(QStringLiteral("转角度: 上游节点暂无输出，使用固定角度 %1°").arg(inputText),
                                QStringLiteral("WARNING"));
            }
        }

        bool parseOk = false;
        const double inputAngle = AngleConverter::parseDegrees(inputText, &parseOk);
        if (!parseOk) {
            emit logMessage(QStringLiteral("转角度失败: 输入值无效 %1").arg(inputText), QStringLiteral("ERROR"));
            completeNode(false);
            break;
        }
        if (inputAngle < 0.0) {
            emit logMessage(QStringLiteral("转角度失败: 输入角度不能为负值 (%1°)").arg(inputText),
                            QStringLiteral("ERROR"));
            completeNode(false);
            break;
        }

        const double targetAngle = AngleConverter::motorTargetDegrees(inputAngle);
        const QString targetText = AngleConverter::formatDegrees(targetAngle, 3);
        if (targetAngle < 0.0) {
            emit logMessage(QStringLiteral("转角度失败: 目标角度不能为负值 (%1°)").arg(targetText),
                            QStringLiteral("ERROR"));
            completeNode(false);
            break;
        }

        QString portId = node.config.value(QStringLiteral("serialPortId")).toString();
        if (portId.isEmpty()) {
            emit logMessage(QStringLiteral("转角度失败: 未选择串口"), QStringLiteral("ERROR"));
            completeNode(false);
            break;
        }

        const double currentAngle = AppSettings::instance()->motorCurrentAngle(portId);

        double speedUi = node.config.value(QStringLiteral("speed")).toDouble(100.0);
        if (speedUi > 100.0)
            speedUi = speedUi * 100.0 / 6000.0;
        const float speed = static_cast<float>(speedUi);

        QString errorMessage;
        if (!AppSettings::instance()->moveMotorToTarget(portId, speed, targetAngle, &errorMessage)) {
            emit logMessage(QStringLiteral("转角度发送失败: %1").arg(errorMessage), QStringLiteral("ERROR"));
            completeNode(false);
            break;
        }

        m_context.insert(QStringLiteral("lastConvertedAngle"), targetText);
        m_context.insert(QStringLiteral("angle_") + node.id, targetText);

        emit logMessage(QStringLiteral("转角度: 当前 %1° → 目标 %2°，帧内发送绝对角 %2°，转完当前角度已更新为 %2° (速度 %3%)")
                           .arg(AngleConverter::formatDegrees(currentAngle, 3))
                           .arg(targetText)
                           .arg(speed),
                       QStringLiteral("SUCCESS"));
        completeNode(true);
        break;
    }
    case FlowNodeType::HomeAngle: {
        const QString sourceId = node.config.value(QStringLiteral("sourceNodeId")).toString().trimmed();
        bool inputOk = false;
        const QString inputText = resolveAngleInput(node, &inputOk);
        if (!inputOk) {
            emit logMessage(QStringLiteral("回零点失败: 无法获取输入角度，请配置固定角度或连接上游节点"),
                            QStringLiteral("ERROR"));
            completeNode(false);
            break;
        }
        if (!sourceId.isEmpty()) {
            const QString outKey = QStringLiteral("out_") + sourceId;
            const bool hasUpstream = m_context.contains(outKey)
                                     && !m_context.value(outKey).toString().trimmed().isEmpty();
            if (!hasUpstream) {
                emit logMessage(QStringLiteral("回零点: 上游节点暂无输出，使用固定角度 %1°").arg(inputText),
                                QStringLiteral("WARNING"));
            }
        }

        bool parseOk = false;
        const double homingAngle = AngleConverter::parseDegrees(inputText, &parseOk);
        if (!parseOk) {
            emit logMessage(QStringLiteral("回零点失败: 输入值无效 %1").arg(inputText), QStringLiteral("ERROR"));
            completeNode(false);
            break;
        }

        QString portId = node.config.value(QStringLiteral("serialPortId")).toString();
        if (portId.isEmpty()) {
            emit logMessage(QStringLiteral("回零点失败: 未选择串口"), QStringLiteral("ERROR"));
            completeNode(false);
            break;
        }

        double speedUi = node.config.value(QStringLiteral("speed")).toDouble(100.0);
        if (speedUi > 100.0)
            speedUi = speedUi * 100.0 / 6000.0;
        const float speed = static_cast<float>(speedUi);

        QString errorMessage;
        if (!AppSettings::instance()->moveMotorHome(portId, speed,
                                                    AngleConverter::motorTargetDegrees(homingAngle),
                                                    &errorMessage)) {
            emit logMessage(QStringLiteral("回零点发送失败: %1").arg(errorMessage), QStringLiteral("ERROR"));
            completeNode(false);
            break;
        }

        m_context.insert(QStringLiteral("lastConvertedAngle"), QStringLiteral("0"));
        m_context.insert(QStringLiteral("angle_") + node.id, QStringLiteral("0"));

        emit logMessage(QStringLiteral("回零点: 已发送转动 %1°，当前角度已标为 0 (速度 %2%)")
                           .arg(AngleConverter::formatDegrees(homingAngle))
                           .arg(speed),
                       QStringLiteral("SUCCESS"));
        completeNode(true);
        break;
    }
    case FlowNodeType::SaveImage: {
        QString pathError;
        const QString savePath = resolveSaveImagePath(node, &pathError);
        if (savePath.isEmpty()) {
            emit logMessage(QStringLiteral("存图失败: %1").arg(pathError), QStringLiteral("ERROR"));
            completeNode(false);
            break;
        }

        const QString sourceNodeId = resolveMatSourceNodeId(node);
        if (sourceNodeId.isEmpty()) {
            emit logMessage(QStringLiteral("存图失败: 未选择 mat 来源"), QStringLiteral("ERROR"));
            completeNode(false);
            break;
        }

        const FlowGraphNode sourceNode = m_nodes.value(sourceNodeId);
        const QString sourceTitle = sourceNode.title.isEmpty() ? sourceNodeId.left(8) : sourceNode.title;

        QByteArray imageData = cachedMatImage(sourceNodeId);
        if (!imageData.isEmpty()) {
            QString saveError;
            if (!ImagePathHelper::saveImageData(imageData, savePath, &saveError)) {
                emit logMessage(QStringLiteral("存图失败: %1").arg(saveError), QStringLiteral("ERROR"));
                completeNode(false);
                break;
            }
            m_context.insert(QStringLiteral("lastSavedImagePath"), savePath);
            m_context.insert(QStringLiteral("imagePath_") + node.id, savePath);
            emit logMessage(QStringLiteral("存图成功: %1（来自 %2 缓存 mat）").arg(savePath, sourceTitle),
                            QStringLiteral("SUCCESS"));
            completeNode(true);
            break;
        }

        QString varName;
        QString serverId;
        if (!matSourceConfig(sourceNodeId, &varName, &serverId)) {
            emit logMessage(QStringLiteral("存图失败: mat 来源无效或未配置 mat 变量"), QStringLiteral("ERROR"));
            completeNode(false);
            break;
        }

        const VisionServerEntry server = resolveVisionServer(serverId);
        if (server.id.isEmpty()) {
            emit logMessage(QStringLiteral("存图失败: 上游视觉服务器无效"), QStringLiteral("ERROR"));
            completeNode(false);
            break;
        }

        QString errorMessage;
        if (!ensureRunnerConnected(server, &errorMessage)) {
            emit logMessage(QStringLiteral("存图失败: %1").arg(errorMessage), QStringLiteral("ERROR"));
            completeNode(false);
            break;
        }

        m_pendingSavePath = savePath;
        QJsonObject params;
        params[QStringLiteral("var_name")] = varName;
        if (!sendVisionCommand(WaitKind::SaveImage, QStringLiteral("read_var"), params, &errorMessage,
                               visionReadTimeoutMs(node, WaitKind::SaveImage))) {
            m_pendingSavePath.clear();
            emit logMessage(QStringLiteral("存图失败: %1").arg(errorMessage), QStringLiteral("ERROR"));
            completeNode(false);
            break;
        }

        emit logMessage(QStringLiteral("存图: 从 %1 读取 mat(%2)，保存到 %3")
                           .arg(sourceTitle, varName, savePath),
                       QStringLiteral("INFO"));
        break;
    }
    default:
        completeNode(true);
        break;
    }
}

void FlowRunner::completeNode(bool success)
{
    if (!m_running)
        return;

    if (++m_nodeStepCount > kMaxFlowSteps) {
        emit logMessage(QStringLiteral("流程执行步数超过 %1，可能存在环路，已中止").arg(kMaxFlowSteps),
                        QStringLiteral("ERROR"));
        finishFlow(false);
        return;
    }

    const FlowGraphNode node = m_nodes.value(m_currentNodeId);
    if (success)
        storeNodeOutput(node);
    emitNodeFinished(node.id, success);

    if (m_singleNodeMode) {
        finishFlow(success);
        return;
    }

    if (!success) {
        finishFlow(false);
        return;
    }

    const QString nextId = resolveNextRunnableNodeId(m_currentNodeId);
    if (nextId.isEmpty()) {
        finishFlow(true);
        return;
    }

    m_currentNodeId = nextId;
    runCurrentNode();
}

void FlowRunner::emitNodeFinished(const QString &nodeId, bool success)
{
    qint64 durationMs = 0;
    const qint64 startMs = m_nodeStartMs.take(nodeId);
    if (startMs > 0)
        durationMs = qMax<qint64>(0, QDateTime::currentMSecsSinceEpoch() - startMs);

    emit nodeFinished(nodeId, success, durationMs);
}

void FlowRunner::finishFlow(bool success)
{
    if (!m_running)
        return;

    resetAsyncWaitState();

    if (!m_savedFlows.isEmpty()) {
        const QString subFlowId = m_flowId;
        const QString subFlowName = m_flowName;

        emit logMessage(QStringLiteral("子流程「%1」%2")
                            .arg(subFlowName, success ? QStringLiteral("运行完成") : QStringLiteral("运行失败")),
                        success ? QStringLiteral("SUCCESS") : QStringLiteral("ERROR"));
        emit flowFinished(subFlowId, success);

        m_running = false;
        m_singleNodeMode = false;
        m_nodeStartMs.clear();
        m_singleNodeTitle.clear();
        resumeParentFlowAfterSubFlow(success);
        return;
    }

    m_running = false;
    m_singleNodeMode = false;
    m_nodeStartMs.clear();

    QString flowLabel;
    if (!m_singleNodeTitle.isEmpty()) {
        flowLabel = QStringLiteral("节点「%1」").arg(m_singleNodeTitle);
        m_singleNodeTitle.clear();
    } else if (m_flowName.isEmpty()) {
        flowLabel = QStringLiteral("单节点");
    } else {
        flowLabel = QStringLiteral("流程「%1」").arg(m_flowName);
    }

    emit logMessage(QStringLiteral("%1%2")
                        .arg(flowLabel, success ? QStringLiteral("运行完成") : QStringLiteral("运行失败")),
                    success ? QStringLiteral("SUCCESS") : QStringLiteral("ERROR"));
    emit flowFinished(m_flowId, success);
}

QString FlowRunner::nextNodeId(const QString &nodeId) const
{
    const FlowGraphNode node = m_nodes.value(nodeId);
    if (node.nextIds.isEmpty())
        return QString();
    return node.nextIds.first();
}

void FlowRunner::goToNode(const QString &nodeId)
{
    if (!m_running || nodeId.isEmpty())
        return;
    const QString runnableId = resolveRunnableNodeId(nodeId);
    if (runnableId.isEmpty()) {
        emit logMessage(QStringLiteral("分支下游模块均已禁用，流程结束"), QStringLiteral("WARNING"));
        finishFlow(true);
        return;
    }
    m_currentNodeId = runnableId;
    runCurrentNode();
}

void FlowRunner::runBranchTarget(const BranchMatchResult &match)
{
    if (!m_running || match.targetId.isEmpty())
        return;

    const FlowGraphNode targetNode = m_nodes.value(match.targetId);
    if (targetNode.id.isEmpty()) {
        emit logMessage(QStringLiteral("分支: 下游节点不存在或已失效"), QStringLiteral("ERROR"));
        finishFlow(false);
        return;
    }

    emit logMessage(QStringLiteral("分支: 执行下游节点 %1").arg(targetNode.title), QStringLiteral("SUCCESS"));
    goToNode(match.targetId);
}

BranchMatchResult FlowRunner::resolveBranchMatch(const FlowGraphNode &node)
{
    BranchMatchResult result;
    const QJsonArray branches = node.config.value(QStringLiteral("branches")).toArray();
    for (int i = 0; i < branches.size(); ++i) {
        const QJsonObject branchConfig = branches.at(i).toObject();
        if (!evaluateBranchEntry(node, branchConfig))
            continue;

        result.matched = true;
        result.branchIndex = i;
        result.branchName = branchConfig.value(QStringLiteral("name")).toString(
            QStringLiteral("分支%1").arg(i + 1));
        result.targetId = resolveBranchTargetId(node, i);
        const QString targetTitle = m_nodes.value(result.targetId).title;
        emit logMessage(QStringLiteral("分支命中: 第 %1 行「%2」→ 连线 %1「%3」")
                            .arg(i + 1)
                            .arg(result.branchName, targetTitle.isEmpty()
                                                         ? QStringLiteral("未连接")
                                                         : targetTitle),
                        QStringLiteral("INFO"));
        return result;
    }
    return result;
}

bool FlowRunner::readPlcNodeValue(const FlowGraphNode &readPlcNode, QString *errorMessage)
{
    if (readPlcNode.type != FlowNodeType::ReadPlc) {
        if (errorMessage)
            *errorMessage = QStringLiteral("输入源不是读 PLC 模块");
        return false;
    }

    const QString outKey = QStringLiteral("out_") + readPlcNode.id;
    if (m_context.contains(outKey))
        return true;

    const QString variableId = readPlcNode.config.value(QStringLiteral("variableId")).toString();
    const PlcVariableEntry entry = findPlcVariable(variableId);
    if (entry.id.isEmpty()) {
        if (errorMessage)
            *errorMessage = QStringLiteral("读 PLC 模块「%1」未配置变量").arg(readPlcNode.title);
        return false;
    }

    QString value;
    QString readError;
    if (!PlcClient::instance()->readVariable(entry, &value, &readError)) {
        if (errorMessage)
            *errorMessage = readError;
        return false;
    }

    m_context.insert(QStringLiteral("lastPlcValue"), value);
    m_context.insert(QStringLiteral("plc_") + entry.id, value);
    m_context.insert(outKey, value);

    QJsonObject outputs;
    outputs[QStringLiteral("value")] = value;
    outputs[QStringLiteral("variableId")] = entry.id;
    setNodeOutputs(readPlcNode.id, outputs);
    return true;
}

bool FlowRunner::readVisionVarNodeValue(const FlowGraphNode &readVisionNode, QString *errorMessage)
{
    if (readVisionNode.type != FlowNodeType::ReadVisionVar) {
        if (errorMessage)
            *errorMessage = QStringLiteral("输入源不是读视觉变量模块");
        return false;
    }
    if (isMatReadVisionVarNode(readVisionNode)) {
        if (errorMessage)
            *errorMessage = QStringLiteral("分支条件不支持 mat/image 类型视觉变量");
        return false;
    }

    const QString outKey = QStringLiteral("out_") + readVisionNode.id;
    if (m_context.contains(outKey))
        return true;

    const QString varName = readVisionNode.config.value(QStringLiteral("varName")).toString();
    if (varName.isEmpty()) {
        if (errorMessage)
            *errorMessage = QStringLiteral("读视觉变量模块「%1」未配置变量名").arg(readVisionNode.title);
        return false;
    }

    const VisionServerEntry server =
        resolveVisionServer(readVisionNode.config.value(QStringLiteral("serverId")).toString());
    if (server.id.isEmpty()) {
        if (errorMessage)
            *errorMessage = QStringLiteral("读视觉变量模块「%1」未配置视觉服务器").arg(readVisionNode.title);
        return false;
    }

    QString connectError;
    if (!ensureRunnerConnected(server, &connectError)) {
        if (errorMessage)
            *errorMessage = connectError;
        return false;
    }

    QJsonObject params;
    params[QStringLiteral("var_name")] = varName;
    const QString valueType = readVisionNode.config.value(QStringLiteral("valueType")).toString();
    if (!valueType.isEmpty())
        params[QStringLiteral("type")] = valueType;

    VisionSyncResult syncResult;
    VisionClientManager *manager = VisionClientManager::instance();
    if (QThread::currentThread() == QCoreApplication::instance()->thread()) {
        syncResult = manager->sendCommandSyncForServer(server.id, QStringLiteral("read_var"), params,
                                                       kVisionResponseTimeoutMs);
    } else {
        QMetaObject::invokeMethod(manager, "sendCommandSyncForServer", Qt::BlockingQueuedConnection,
                                  Q_RETURN_ARG(VisionSyncResult, syncResult),
                                  Q_ARG(QString, server.id),
                                  Q_ARG(QString, QStringLiteral("read_var")),
                                  Q_ARG(QJsonObject, params),
                                  Q_ARG(int, kVisionResponseTimeoutMs));
    }

    if (!syncResult.ok) {
        if (errorMessage)
            *errorMessage = syncResult.error.isEmpty()
                                ? QStringLiteral("读取视觉变量 %1 超时").arg(varName)
                                : syncResult.error;
        return false;
    }

    const QJsonObject response = syncResult.response;
    if (!response.value(QStringLiteral("success")).toBool(true)) {
        if (errorMessage)
            *errorMessage = response.value(QStringLiteral("error")).toString(QStringLiteral("读取视觉变量失败"));
        return false;
    }

    const QJsonValue varValue = response.value(QStringLiteral("var_value"));
    if (isImageVarResponse(response, varValue)) {
        if (errorMessage)
            *errorMessage = QStringLiteral("分支条件不支持 mat/image 类型视觉变量");
        return false;
    }

    const QString value = varValue.toVariant().toString();
    m_context.insert(QStringLiteral("lastVisionVarValue"), value);
    m_context.insert(QStringLiteral("lastVisionResult"), value);
    m_context.insert(QStringLiteral("vision_") + varName, value);
    m_context.insert(outKey, value);

    QJsonObject outputs;
    outputs[QStringLiteral("value")] = value;
    outputs[QStringLiteral("varName")] = varName;
    if (!valueType.isEmpty())
        outputs[QStringLiteral("valueType")] = valueType;
    setNodeOutputs(readVisionNode.id, outputs);
    return true;
}

bool FlowRunner::prepareBranchInputs(const FlowGraphNode &branchNode, QString *errorMessage)
{
    Q_UNUSED(errorMessage);
    QSet<QString> inputSourceNodeIds;
    const QJsonArray branches = branchNode.config.value(QStringLiteral("branches")).toArray();
    for (const QJsonValue &value : branches) {
        const QString sourceNodeId = value.toObject().value(QStringLiteral("sourceNodeId")).toString();
        if (!sourceNodeId.isEmpty())
            inputSourceNodeIds.insert(sourceNodeId);
    }

    for (auto it = m_nodes.constBegin(); it != m_nodes.constEnd(); ++it) {
        const FlowGraphNode &candidate = it.value();
        if (candidate.type != FlowNodeType::ReadPlc && candidate.type != FlowNodeType::ReadVisionVar)
            continue;
        if (candidate.type == FlowNodeType::ReadVisionVar && isMatReadVisionVarNode(candidate))
            continue;
        if (candidate.nextIds.contains(branchNode.id))
            inputSourceNodeIds.insert(candidate.id);
    }

    for (const QString &nodeId : inputSourceNodeIds) {
        const FlowGraphNode sourceNode = m_nodes.value(nodeId);
        if (sourceNode.id.isEmpty())
            continue;

        QString readError;
        bool readOk = false;
        if (sourceNode.type == FlowNodeType::ReadPlc)
            readOk = readPlcNodeValue(sourceNode, &readError);
        else if (sourceNode.type == FlowNodeType::ReadVisionVar)
            readOk = readVisionVarNodeValue(sourceNode, &readError);

        if (!readOk && !m_context.contains(QStringLiteral("out_") + nodeId)) {
            const QString sourceLabel = sourceNode.type == FlowNodeType::ReadPlc
                                            ? QStringLiteral("读 PLC")
                                            : QStringLiteral("读视觉变量");
            emit logMessage(QStringLiteral("分支: 读取 %1「%2」失败: %3，跳过该输入")
                                .arg(sourceLabel, sourceNode.title, readError),
                            QStringLiteral("WARNING"));
        }
    }

    return true;
}

QString FlowRunner::branchEntryActualValue(const FlowGraphNode &branchNode,
                                           const QString &sourceNodeId,
                                           bool *hasValue) const
{
    if (hasValue)
        *hasValue = false;

    const auto outKey = [](const QString &nodeId) {
        return QStringLiteral("out_") + nodeId;
    };

    if (!sourceNodeId.isEmpty()) {
        const QString output = nodeOutputString(sourceNodeId);
        if (!output.isEmpty()) {
            if (hasValue)
                *hasValue = true;
            return output.trimmed();
        }

        const FlowGraphNode sourceNode = m_nodes.value(sourceNodeId);
        if ((sourceNode.type == FlowNodeType::ReadPlc || sourceNode.type == FlowNodeType::ReadVisionVar)
            && m_context.contains(outKey(sourceNodeId))) {
            if (hasValue)
                *hasValue = true;
            return m_context.value(outKey(sourceNodeId)).toString().trimmed();
        }
    }

    for (auto it = m_nodes.constBegin(); it != m_nodes.constEnd(); ++it) {
        const FlowGraphNode &candidate = it.value();
        if (candidate.type != FlowNodeType::ReadPlc && candidate.type != FlowNodeType::ReadVisionVar)
            continue;
        if (candidate.type == FlowNodeType::ReadVisionVar && isMatReadVisionVarNode(candidate))
            continue;
        if (!candidate.nextIds.contains(branchNode.id))
            continue;
        if (m_context.contains(outKey(it.key()))) {
            if (hasValue)
                *hasValue = true;
            return m_context.value(outKey(it.key())).toString().trimmed();
        }
    }

    if (m_context.contains(QStringLiteral("lastVisionVarValue"))) {
        if (hasValue)
            *hasValue = true;
        return m_context.value(QStringLiteral("lastVisionVarValue")).toString().trimmed();
    }

    if (m_context.contains(QStringLiteral("lastPlcValue"))) {
        if (hasValue)
            *hasValue = true;
        return m_context.value(QStringLiteral("lastPlcValue")).toString().trimmed();
    }

    return QString();
}

QString FlowRunner::resolveBranchTargetId(const FlowGraphNode &node, int branchIndex) const
{
    return node.branchNext.value(branchIndex);
}

bool FlowRunner::startBranchSubFlow(const FlowGraphNode &node, const BranchMatchResult &match)
{
    SavedFlowState saved;
    saved.flowId = m_flowId;
    saved.flowName = m_flowName;
    saved.nodes = m_nodes;
    saved.context = m_context;
    saved.resumeNodeId = match.targetId;
    m_savedFlows.push(saved);

    const QString subFlowName = FlowStore::flowNameById(match.flowId);
    const QByteArray subFlowData = FlowStore::loadFlowData(match.flowId);
    if (subFlowData.isEmpty()) {
        emit logMessage(QStringLiteral("分支: 子流程「%1」加载失败").arg(subFlowName), QStringLiteral("ERROR"));
        m_savedFlows.pop();
        return false;
    }

    m_flowId = match.flowId;
    m_flowName = subFlowName;
    m_context.clear();
    if (!loadFlowGraphFromData(subFlowData)) {
        emit logMessage(QStringLiteral("分支: 子流程「%1」无效").arg(subFlowName), QStringLiteral("ERROR"));
        m_savedFlows.pop();
        m_flowId = saved.flowId;
        m_flowName = saved.flowName;
        m_nodes = saved.nodes;
        m_context = saved.context;
        return false;
    }

    emit logMessage(QStringLiteral("分支「%1」: 开始执行流程「%2」")
                        .arg(match.branchName, subFlowName),
                    QStringLiteral("INFO"));
    Q_UNUSED(node);
    if (startLoadedFlow())
        return true;

    m_flowId = saved.flowId;
    m_flowName = saved.flowName;
    m_nodes = saved.nodes;
    m_context = saved.context;
    m_savedFlows.pop();
    return false;
}

void FlowRunner::resumeParentFlowAfterSubFlow(bool subFlowSuccess)
{
    if (m_savedFlows.isEmpty())
        return;

    const SavedFlowState saved = m_savedFlows.pop();
    m_flowId = saved.flowId;
    m_flowName = saved.flowName;
    m_nodes = saved.nodes;
    m_context = saved.context;

    if (!subFlowSuccess) {
        finishFlow(false);
        return;
    }

    if (saved.resumeNodeId.isEmpty()) {
        emit logMessage(QStringLiteral("主流程继续（分支无下游连线）"), QStringLiteral("INFO"));
        finishFlow(true);
        return;
    }

    m_running = true;
    m_waitKind = WaitKind::None;
    m_activeVisionClient = nullptr;
    m_pendingRequestId.clear();
    emit logMessage(QStringLiteral("主流程继续: 执行下游节点 %1")
                        .arg(m_nodes.value(saved.resumeNodeId).title),
                    QStringLiteral("INFO"));
    BranchMatchResult resumeMatch;
    resumeMatch.matched = true;
    resumeMatch.targetId = saved.resumeNodeId;
    runBranchTarget(resumeMatch);
}

bool FlowRunner::evaluateBranchEntry(const FlowGraphNode &branchNode, const QJsonObject &entry) const
{
    const QString op = entry.value(QStringLiteral("operator")).toString(QStringLiteral("=="));
    const QString compareValue = entry.value(QStringLiteral("compareValue")).toString().trimmed();
    const QString sourceNodeId = entry.value(QStringLiteral("sourceNodeId")).toString();
    bool hasActual = false;
    const QString actual = branchEntryActualValue(branchNode, sourceNodeId, &hasActual);
    if (!hasActual)
        return false;

    return compareBranchValues(actual, compareValue, op);
}

void FlowRunner::storeNodeOutput(const FlowGraphNode &node)
{
    QJsonObject outputs;
    const QString nodeKey = node.id;

    switch (node.type) {
    case FlowNodeType::ReadPlc: {
        const QString varId = node.config.value(QStringLiteral("variableId")).toString();
        const QString value = m_context.value(QStringLiteral("plc_") + varId).toString();
        outputs[QStringLiteral("value")] = value;
        if (!varId.isEmpty())
            outputs[QStringLiteral("variableId")] = varId;
        break;
    }
    case FlowNodeType::WritePlc: {
        bool valueOk = false;
        const QString value = resolveInputBindingValue(
            node.config, QStringLiteral("value"), FlowPortValueType::String, node.id, m_nodes,
            m_predecessors, m_context, &valueOk, nullptr);
        outputs[QStringLiteral("value")] = valueOk ? value : node.config.value(QStringLiteral("value")).toString();
        outputs[QStringLiteral("variableId")] = node.config.value(QStringLiteral("variableId")).toString();
        break;
    }
    case FlowNodeType::ReadVisionVar: {
        const QString varName = node.config.value(QStringLiteral("varName")).toString();
        const QString valueType = node.config.value(QStringLiteral("valueType")).toString();
        QString value = m_context.value(QStringLiteral("vision_") + varName).toString();
        if (value.isEmpty() && isMatReadVisionVarNode(node)) {
            const QByteArray matData = cachedMatImage(nodeKey);
            if (!matData.isEmpty())
                value = QStringLiteral("(mat, %1 bytes)").arg(matData.size());
        }
        outputs[QStringLiteral("value")] = value;
        if (!varName.isEmpty())
            outputs[QStringLiteral("varName")] = varName;
        if (!valueType.isEmpty())
            outputs[QStringLiteral("valueType")] = valueType;
        break;
    }
    case FlowNodeType::ReadImage: {
        const QString varName = node.config.value(QStringLiteral("varName")).toString(QStringLiteral("image"));
        QString value = m_context.value(QStringLiteral("readImageValue_") + nodeKey).toString();
        if (value.isEmpty())
            value = varName;
        const QByteArray matData = cachedMatImage(nodeKey);
        if (!matData.isEmpty())
            value = QStringLiteral("%1 (mat, %2 bytes)").arg(varName).arg(matData.size());
        outputs[QStringLiteral("value")] = value;
        outputs[QStringLiteral("varName")] = varName;
        break;
    }
    case FlowNodeType::VisionProcess: {
        const QString result = m_context.value(QStringLiteral("visionProcessResult_") + nodeKey).toString();
        outputs[QStringLiteral("value")] = result.isEmpty()
                                                 ? m_context.value(QStringLiteral("lastVisionResult")).toString()
                                                 : result;
        break;
    }
    case FlowNodeType::DisplayView: {
        const QString varName = m_context.value(QStringLiteral("displayValue_") + nodeKey).toString();
        outputs[QStringLiteral("value")] = varName;
        if (!varName.isEmpty())
            outputs[QStringLiteral("varName")] = varName;
        outputs[QStringLiteral("windowIndex")] = node.config.value(QStringLiteral("windowIndex")).toInt(0);
        const QString resultText = m_context.value(QStringLiteral("displayResult_") + nodeKey).toString();
        if (!resultText.isEmpty())
            outputs[QStringLiteral("result")] = resultText;
        break;
    }
    case FlowNodeType::WriteVisionVar: {
        const QString varName = node.config.value(QStringLiteral("varName")).toString();
        bool valueOk = false;
        const QString value = resolveInputBindingValue(
            node.config, QStringLiteral("value"), FlowPortValueType::String, node.id, m_nodes,
            m_predecessors, m_context, &valueOk, nullptr);
        outputs[QStringLiteral("value")] = valueOk ? value : node.config.value(QStringLiteral("value")).toString();
        outputs[QStringLiteral("varName")] = varName;
        break;
    }
    case FlowNodeType::Delay: {
        bool delayOk = false;
        const QString delayText = resolveInputBindingValue(
            node.config, QStringLiteral("delayMs"), FlowPortValueType::Int, node.id, m_nodes,
            m_predecessors, m_context, &delayOk, nullptr);
        outputs[QStringLiteral("value")] = delayOk ? delayText.toInt() : node.config.value(QStringLiteral("delayMs")).toInt(500);
        break;
    }
    case FlowNodeType::Branch: {
        if (!nodeOutputs(nodeKey).isEmpty())
            return;
        outputs[QStringLiteral("value")] = m_context.value(QStringLiteral("out_") + nodeKey).toString();
        break;
    }
    case FlowNodeType::ConvertAngle:
        outputs[QStringLiteral("value")] = m_context.value(QStringLiteral("angle_") + nodeKey).toString();
        break;
    case FlowNodeType::HomeAngle:
        outputs[QStringLiteral("value")] = QStringLiteral("0");
        break;
    case FlowNodeType::SaveImage: {
        const QString path = m_context.value(QStringLiteral("imagePath_") + nodeKey).toString();
        outputs[QStringLiteral("value")] = path;
        outputs[QStringLiteral("path")] = path;
        break;
    }
    default:
        return;
    }

    setNodeOutputs(nodeKey, outputs);
}

PlcVariableEntry FlowRunner::findPlcVariable(const QString &variableId) const
{
    for (const PlcVariableEntry &entry : AppSettings::instance()->plcVariables()) {
        if (entry.id == variableId)
            return entry;
    }
    return PlcVariableEntry();
}

VisionServerEntry FlowRunner::findVisionServer(const QString &serverId) const
{
    for (const VisionServerEntry &entry : AppSettings::instance()->visionServers()) {
        if (entry.id == serverId)
            return entry;
    }
    return VisionServerEntry();
}

VisionServerEntry FlowRunner::resolveVisionServer(const QString &serverId) const
{
    return findVisionServer(serverId);
}

QString FlowRunner::resolveAngleInput(const FlowGraphNode &node, bool *ok) const
{
    QString errorMessage;
    const QString text = resolveInputBindingValue(
        node.config, QStringLiteral("angle"), FlowPortValueType::Float, node.id, m_nodes,
        m_predecessors, m_context, ok, &errorMessage);
    if (ok && *ok) {
        bool parsed = false;
        AngleConverter::parseDegrees(text, &parsed);
        if (!parsed) {
            if (ok)
                *ok = false;
            return QString();
        }
        return text;
    }
    if (ok)
        *ok = false;
    return QString();
}

QString FlowRunner::resolvePathSourceValue(const QString &sourceNodeId) const
{
    if (sourceNodeId.isEmpty())
        return QString();

    const QString output = nodeOutputString(sourceNodeId);
    if (!output.isEmpty())
        return output;

    const FlowGraphNode sourceNode = m_nodes.value(sourceNodeId);
    if (sourceNode.type == FlowNodeType::ReadPlc) {
        const QString varId = sourceNode.config.value(QStringLiteral("variableId")).toString();
        if (!varId.isEmpty())
            return m_context.value(QStringLiteral("plc_") + varId).toString();
    }
    return QString();
}

QString FlowRunner::resolvePlcPathValue(const QString &variableId) const
{
    if (variableId.isEmpty())
        return QString();
    return m_context.value(QStringLiteral("plc_") + variableId).toString();
}

QString FlowRunner::resolveSaveImagePath(const FlowGraphNode &node, QString *errorMessage) const
{
    QString saveFolder = node.config.value(QStringLiteral("saveFolder")).toString().trimmed();
    QJsonArray segments = node.config.value(QStringLiteral("pathSegments")).toArray();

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

    if (saveFolder.isEmpty()) {
        if (errorMessage)
            *errorMessage = QStringLiteral("未选择保存文件夹");
        return QString();
    }

    if (segments.isEmpty()) {
        if (errorMessage)
            *errorMessage = QStringLiteral("未配置文件名片段");
        return QString();
    }

    const QString fileName = ImagePathHelper::resolvePathSegments(
        segments,
        [this](const QString &sourceNodeId) { return resolvePathSourceValue(sourceNodeId); },
        [this](const QString &variableId) { return resolvePlcPathValue(variableId); });
    if (fileName.trimmed().isEmpty()) {
        if (errorMessage)
            *errorMessage = QStringLiteral("文件名为空");
        return QString();
    }

    return QDir(saveFolder).filePath(fileName);
}

void FlowRunner::cacheMatImage(const QString &nodeId, const QByteArray &imageData, const QString &varName)
{
    if (nodeId.isEmpty() || imageData.isEmpty())
        return;
    m_matCache.insert(nodeId, imageData);
    if (!varName.isEmpty())
        m_matVarCache.insert(nodeId, varName);
    m_context.insert(QStringLiteral("mat_") + nodeId, imageData);
    if (!varName.isEmpty())
        m_context.insert(QStringLiteral("matVar_") + nodeId, varName);
    m_context.insert(QStringLiteral("lastMatNodeId"), nodeId);
}

QByteArray FlowRunner::cachedMatImage(const QString &sourceNodeId) const
{
    if (sourceNodeId.isEmpty())
        return QByteArray();
    if (m_matCache.contains(sourceNodeId))
        return m_matCache.value(sourceNodeId);
    return m_context.value(QStringLiteral("mat_") + sourceNodeId).toByteArray();
}

bool FlowRunner::isMatReadVisionVarNode(const FlowGraphNode &node) const
{
    if (node.type != FlowNodeType::ReadVisionVar)
        return false;
    if (VisionVariableFetcher::isMatLikeType(node.config.value(QStringLiteral("valueType")).toString()))
        return true;
    return !cachedMatImage(node.id).isEmpty();
}

bool FlowRunner::matSourceConfig(const QString &sourceNodeId, QString *varName, QString *serverId) const
{
    const FlowGraphNode sourceNode = m_nodes.value(sourceNodeId);
    if (sourceNode.id.isEmpty() || !isMatReadVisionVarNode(sourceNode))
        return false;

    if (varName)
        *varName = sourceNode.config.value(QStringLiteral("varName")).toString();
    if (serverId)
        *serverId = sourceNode.config.value(QStringLiteral("serverId")).toString();
    return varName && !varName->isEmpty() && serverId && !serverId->isEmpty();
}

QString FlowRunner::resolveMatSourceNodeId(const FlowGraphNode &consumerNode) const
{
    const QString configured = consumerNode.config.value(QStringLiteral("sourceNodeId")).toString().trimmed();
    if (configured.isEmpty())
        return QString();

    const FlowGraphNode sourceNode = m_nodes.value(configured);
    if (isMatReadVisionVarNode(sourceNode))
        return configured;
    return QString();
}

bool FlowRunner::resolveBoolSourceValue(const QString &sourceNodeId, bool *value, QString *errorMessage)
{
    if (sourceNodeId.isEmpty()) {
        if (errorMessage)
            *errorMessage = QStringLiteral("未配置 bool 来源");
        return false;
    }

    const FlowGraphNode sourceNode = m_nodes.value(sourceNodeId);
    if (sourceNode.id.isEmpty()) {
        if (errorMessage)
            *errorMessage = QStringLiteral("bool 来源节点不存在");
        return false;
    }

    if (sourceNode.type == FlowNodeType::ReadVisionVar) {
        if (isMatReadVisionVarNode(sourceNode)) {
            if (errorMessage)
                *errorMessage = QStringLiteral("OK/NG 来源不能是 mat/image 类型视觉变量");
            return false;
        }
        if (!readVisionVarNodeValue(sourceNode, errorMessage))
            return false;
    } else {
        if (errorMessage)
            *errorMessage = QStringLiteral("OK/NG 来源必须是读视觉变量模块");
        return false;
    }

    QString raw = nodeOutputString(sourceNodeId);
    if (raw.isEmpty())
        raw = m_context.value(QStringLiteral("out_") + sourceNodeId).toString();
    if (raw.isEmpty() && sourceNode.type == FlowNodeType::ReadVisionVar) {
        const QString varName = sourceNode.config.value(QStringLiteral("varName")).toString();
        if (!varName.isEmpty())
            raw = m_context.value(QStringLiteral("vision_") + varName).toString();
    }

    bool parsed = false;
    bool boolValue = parseBoolishValue(raw, &parsed);
    if (!parsed) {
        bool okNum = false;
        const double num = raw.toDouble(&okNum);
        if (okNum) {
            parsed = true;
            boolValue = qAbs(num) >= 1e-9;
        }
    }
    if (!parsed) {
        if (errorMessage)
            *errorMessage = QStringLiteral("无法解析 bool 值: %1").arg(raw);
        return false;
    }

    if (value)
        *value = boolValue;
    return true;
}

void FlowRunner::emitDisplayViewImage(int windowIndex, const QByteArray &imageData, const QString &varName,
                                      const FlowGraphNode &node)
{
    bool showResult = false;
    bool isOk = false;
    const QString boolSourceId = node.config.value(QStringLiteral("boolSourceNodeId")).toString().trimmed();
    if (!boolSourceId.isEmpty()) {
        bool boolValue = false;
        QString boolError;
        if (resolveBoolSourceValue(boolSourceId, &boolValue, &boolError)) {
            showResult = true;
            isOk = boolValue;
            m_context.insert(QStringLiteral("displayResult_") + node.id, isOk ? QStringLiteral("OK")
                                                                              : QStringLiteral("NG"));
        } else {
            emit logMessage(QStringLiteral("显示界面: bool 结果读取失败（%1），仅显示图像").arg(boolError),
                            QStringLiteral("WARNING"));
        }
    }

    emit displayImageAt(windowIndex, imageData, varName, showResult, isOk);
}

bool FlowRunner::ensureRunnerConnected(const VisionServerEntry &server, QString *errorMessage)
{
    VisionClientManager *manager = VisionClientManager::instance();
    VisionConnectResult connectResult;
    if (QThread::currentThread() == QCoreApplication::instance()->thread()) {
        connectResult = manager->ensureServerConnected(server.id);
    } else {
        QMetaObject::invokeMethod(manager, "ensureServerConnected", Qt::BlockingQueuedConnection,
                                  Q_RETURN_ARG(VisionConnectResult, connectResult),
                                  Q_ARG(QString, server.id));
    }

    if (!connectResult.ok) {
        if (errorMessage)
            *errorMessage = connectResult.error;
        m_activeVisionClient = nullptr;
        m_activeServerId.clear();
        return false;
    }

    m_activeVisionClient = manager->clientForServer(server.id);
    m_activeServerId = server.id;
    return m_activeVisionClient != nullptr;
}

QString FlowRunner::sendRunnerCommand(const QString &command, const QJsonObject &params, QString *errorMessage)
{
    if (m_activeServerId.isEmpty()) {
        if (errorMessage)
            *errorMessage = QStringLiteral("视觉服务器未连接");
        return QString();
    }

    VisionClientManager *manager = VisionClientManager::instance();
    QString requestId;
    if (QThread::currentThread() == QCoreApplication::instance()->thread()) {
        requestId = manager->sendCommandForServer(m_activeServerId, command, params);
    } else {
        QMetaObject::invokeMethod(manager, "sendCommandForServer", Qt::BlockingQueuedConnection,
                                  Q_RETURN_ARG(QString, requestId),
                                  Q_ARG(QString, m_activeServerId),
                                  Q_ARG(QString, command),
                                  Q_ARG(QJsonObject, params));
    }

    if (!requestId.isEmpty())
        return requestId;

    QString lastError;
    if (m_activeVisionClient)
        lastError = m_activeVisionClient->getLastError();
    if (errorMessage) {
        *errorMessage = lastError.isEmpty() ? QStringLiteral("发送 %1 命令失败").arg(command) : lastError;
    }
    return QString();
}

bool FlowRunner::sendVisionCommand(WaitKind kind, const QString &command, const QJsonObject &params,
                                   QString *errorMessage, int timeoutMs)
{
    m_waitKind = kind;
    if (!m_activeServerId.isEmpty()) {
        VisionClientManager *manager = VisionClientManager::instance();
        if (QThread::currentThread() == QCoreApplication::instance()->thread())
            manager->clearServerReceiveBuffer(m_activeServerId);
        else
            QMetaObject::invokeMethod(manager, "clearServerReceiveBuffer", Qt::BlockingQueuedConnection,
                                      Q_ARG(QString, m_activeServerId));
    }

    const QString requestId = sendRunnerCommand(command, params, errorMessage);
    if (requestId.isEmpty()) {
        m_waitKind = WaitKind::None;
        m_activeVisionClient = nullptr;
        m_pendingRequestId.clear();
        return false;
    }

    m_pendingRequestId = requestId;
    startResponseTimeout(timeoutMs > 0 ? timeoutMs : kVisionResponseTimeoutMs);
    return true;
}

void FlowRunner::scheduleCompleteNode(bool success)
{
    QTimer::singleShot(0, this, [this, success]() {
        if (m_running)
            completeNode(success);
    });
}

void FlowRunner::startResponseTimeout(int timeoutMs)
{
    m_responseTimer.start(timeoutMs > 0 ? timeoutMs : kVisionResponseTimeoutMs);
}

void FlowRunner::stopResponseTimeout()
{
    m_responseTimer.stop();
}

bool FlowRunner::isImageVarResponse(const QJsonObject &response, const QJsonValue &varValue) const
{
    const QString varType = response.value(QStringLiteral("type")).toString();
    if (VisionVariableFetcher::isMatLikeType(varType))
        return true;
    return varValue.isString() && varValue.toString().length() > 100;
}

void FlowRunner::onDelayTimeout()
{
    if (m_waitKind != WaitKind::Delay)
        return;
    m_waitKind = WaitKind::None;
    completeNode(true);
}

void FlowRunner::onResponseTimeout()
{
    if (!m_running || m_waitKind == WaitKind::None)
        return;
    if (m_pendingRequestId.isEmpty() && !m_awaitingVisionProcessComplete)
        return;

    switch (m_waitKind) {
    case WaitKind::VisionRead:
    case WaitKind::VisionProcess:
    case WaitKind::DisplayView:
    case WaitKind::VisionWrite:
    case WaitKind::SaveImage:
        break;
    default:
        return;
    }

    const QString timeoutMessage = m_awaitingVisionProcessComplete
        ? QStringLiteral("等待视觉处理完成超时（未收到 status_update completed）")
        : QStringLiteral("等待视觉服务器响应超时");
    emit logMessage(timeoutMessage, QStringLiteral("ERROR"));
    m_awaitingVisionProcessComplete = false;
    m_waitKind = WaitKind::None;
    m_activeVisionClient = nullptr;
    m_pendingRequestId.clear();
    m_pendingSavePath.clear();
    scheduleCompleteNode(false);
}

void FlowRunner::onVisionResponse(VisionClient *sender, const QJsonObject &response)
{
    if (!m_running)
        return;
    if (m_activeVisionClient && sender != m_activeVisionClient)
        return;

    QString command = response.value(QStringLiteral("command")).toString();
    if (command == QStringLiteral("heartbeat"))
        return;

    if (command == QStringLiteral("status_update") && m_awaitingVisionProcessComplete) {
        handleVisionProcessStatusUpdate(response);
        return;
    }

    if (m_waitKind == WaitKind::None)
        return;

    if (!m_pendingRequestId.isEmpty()) {
        const QString responseId = response.value(QStringLiteral("request_id")).toString();
        if (responseId != m_pendingRequestId)
            return;
    }

    const bool success = response.value(QStringLiteral("success")).toBool();
    if (!success) {
        const QString error = response.value(QStringLiteral("error")).toString(QStringLiteral("未知错误"));
        emit logMessage(QStringLiteral("视觉命令失败: %1").arg(error), QStringLiteral("ERROR"));
        m_waitKind = WaitKind::None;
        m_activeVisionClient = nullptr;
        m_pendingRequestId.clear();
        m_pendingSavePath.clear();
        stopResponseTimeout();
        scheduleCompleteNode(false);
        return;
    }

    if (command.isEmpty() && response.contains(QStringLiteral("var_value")))
        command = QStringLiteral("read_var");

    const WaitKind kind = m_waitKind;
    acknowledgeVisionResponse();

    if (kind == WaitKind::VisionRead && command == QStringLiteral("read_var")) {
        const QString varName = response.value(QStringLiteral("var_name")).toString();
        const QJsonValue varValue = response.value(QStringLiteral("var_value"));

        if (isImageVarResponse(response, varValue)) {
            const QByteArray imageData = QByteArray::fromBase64(varValue.toString().toUtf8());
            cacheMatImage(m_currentNodeId, imageData, varName);
            m_context.insert(QStringLiteral("lastImageVar"), varName);
            const QString matPreview = QStringLiteral("(mat, %1 bytes)").arg(imageData.size());
            m_context.insert(QStringLiteral("vision_") + varName, matPreview);

            const FlowGraphNode currentNode = m_nodes.value(m_currentNodeId);
            if (currentNode.type == FlowNodeType::ReadImage)
                m_context.insert(QStringLiteral("readImageValue_") + m_currentNodeId, varName);

            emit logMessage(QStringLiteral("读取 mat 变量 %1（%2 bytes，已缓存）")
                                .arg(varName)
                                .arg(imageData.size()),
                            QStringLiteral("SUCCESS"));
        } else {
            m_context.insert(QStringLiteral("lastVisionResult"), varValue.toVariant().toString());
            m_context.insert(QStringLiteral("lastVisionVarValue"), varValue.toVariant().toString());
            m_context.insert(QStringLiteral("vision_") + varName, varValue.toVariant().toString());
            emit logMessage(QStringLiteral("读视觉变量 %1 = %2").arg(varName, varValue.toVariant().toString()),
                            QStringLiteral("SUCCESS"));
        }
        m_waitKind = WaitKind::None;
        m_activeVisionClient = nullptr;
        scheduleCompleteNode(true);
        return;
    }

    if (kind == WaitKind::SaveImage && command == QStringLiteral("read_var")) {
        const QString varName = response.value(QStringLiteral("var_name")).toString();
        const QJsonValue varValue = response.value(QStringLiteral("var_value"));

        if (!isImageVarResponse(response, varValue)) {
            emit logMessage(QStringLiteral("存图失败: 变量 %1 不是 mat/image 类型").arg(varName),
                            QStringLiteral("ERROR"));
            m_waitKind = WaitKind::None;
            m_activeVisionClient = nullptr;
            m_pendingSavePath.clear();
            scheduleCompleteNode(false);
            return;
        }

        const QByteArray imageData = QByteArray::fromBase64(varValue.toString().toUtf8());
        const FlowGraphNode saveNode = m_nodes.value(m_currentNodeId);
        const QString sourceNodeId = resolveMatSourceNodeId(saveNode);
        if (!sourceNodeId.isEmpty())
            cacheMatImage(sourceNodeId, imageData, varName);

        QString saveError;
        if (!ImagePathHelper::saveImageData(imageData, m_pendingSavePath, &saveError)) {
            emit logMessage(QStringLiteral("存图失败: %1").arg(saveError), QStringLiteral("ERROR"));
            m_waitKind = WaitKind::None;
            m_activeVisionClient = nullptr;
            m_pendingSavePath.clear();
            scheduleCompleteNode(false);
            return;
        }

        const FlowGraphNode node = m_nodes.value(m_currentNodeId);
        m_context.insert(QStringLiteral("lastSavedImagePath"), m_pendingSavePath);
        if (!node.id.isEmpty())
            m_context.insert(QStringLiteral("imagePath_") + node.id, m_pendingSavePath);

        emit logMessage(QStringLiteral("存图成功: %1").arg(m_pendingSavePath), QStringLiteral("SUCCESS"));
        m_waitKind = WaitKind::None;
        m_activeVisionClient = nullptr;
        m_pendingSavePath.clear();
        scheduleCompleteNode(true);
        return;
    }

    if (kind == WaitKind::DisplayView && command == QStringLiteral("read_var")) {
        const QString varName = response.value(QStringLiteral("var_name")).toString();
        const QJsonValue varValue = response.value(QStringLiteral("var_value"));

        if (!isImageVarResponse(response, varValue)) {
            emit logMessage(QStringLiteral("显示界面失败: 变量 %1 不是 mat/image 类型").arg(varName),
                            QStringLiteral("ERROR"));
            m_waitKind = WaitKind::None;
            m_activeVisionClient = nullptr;
            scheduleCompleteNode(false);
            return;
        }

        const QByteArray imageData = QByteArray::fromBase64(varValue.toString().toUtf8());
        cacheMatImage(m_currentNodeId, imageData, varName);
        m_context.insert(QStringLiteral("displayValue_") + m_currentNodeId, varName);
        const FlowGraphNode displayNode = m_nodes.value(m_currentNodeId);
        emitDisplayViewImage(m_pendingWindowIndex, imageData, varName, displayNode);
        emit logMessage(QStringLiteral("显示界面: 窗口 %1 显示 %2")
                            .arg(m_pendingWindowIndex + 1)
                            .arg(varName),
                        QStringLiteral("SUCCESS"));
        m_waitKind = WaitKind::None;
        m_activeVisionClient = nullptr;
        scheduleCompleteNode(true);
        return;
    }

    if (kind == WaitKind::VisionProcess && command == QStringLiteral("run_once")) {
        const QString message = response.value(QStringLiteral("message")).toString();
        m_context.insert(QStringLiteral("lastVisionResult"), message);
        m_context.insert(QStringLiteral("visionProcessResult_") + m_currentNodeId, message);
        m_awaitingVisionProcessComplete = true;
        m_waitKind = WaitKind::VisionProcess;
        startResponseTimeout(kVisionProcessCompleteTimeoutMs);
        emit logMessage(QStringLiteral("视觉处理: %1，等待 status_update(completed)...")
                            .arg(message.isEmpty() ? QStringLiteral("单次运行已启动") : message),
                        QStringLiteral("INFO"));
        return;
    }

    if (kind == WaitKind::VisionWrite && command == QStringLiteral("write_var")) {
        const QString message = response.value(QStringLiteral("message")).toString();
        const QString varName = response.value(QStringLiteral("var_name")).toString(
            response.value(QStringLiteral("name")).toString());
        emit logMessage(QStringLiteral("写视觉变量 %1 成功%2")
                            .arg(varName,
                                 message.isEmpty() ? QString() : QStringLiteral(": %1").arg(message)),
                        QStringLiteral("SUCCESS"));
        m_waitKind = WaitKind::None;
        m_activeVisionClient = nullptr;
        scheduleCompleteNode(true);
        return;
    }

    emit logMessage(QStringLiteral("视觉命令响应无法识别: command=%1, waitKind=%2")
                        .arg(command.isEmpty() ? QStringLiteral("(空)") : command)
                        .arg(static_cast<int>(kind)),
                    QStringLiteral("ERROR"));
    m_waitKind = WaitKind::None;
    m_activeVisionClient = nullptr;
    m_pendingSavePath.clear();
    scheduleCompleteNode(false);
}
