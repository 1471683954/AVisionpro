#include "FlowNodePortMap.h"
#include "FlowNodeInputBinding.h"
#include "FlowRunner.h"
#include "FlowScene.h"
#include "FlowNodeItem.h"
#include "Settings/AppSettings.h"
#include "Settings/SerialPortEntry.h"

#include <QJsonArray>

namespace {

void put(QJsonObject *map, const QString &key, const QVariant &value)
{
    if (key.isEmpty() || !map)
        return;
    map->insert(key, QJsonValue::fromVariant(value));
}

QString plcVarLabel(const QString &varId)
{
    if (varId.isEmpty())
        return QStringLiteral("未配置");
    for (const PlcVariableEntry &entry : AppSettings::instance()->plcVariables()) {
        if (entry.id == varId)
            return entry.name;
    }
    return varId;
}

QString visionServerLabel(const QString &serverId)
{
    if (serverId.isEmpty())
        return QStringLiteral("未选择");
    const VisionServerEntry server = AppSettings::instance()->serverById(serverId);
    if (!server.id.isEmpty())
        return server.displayText();
    return serverId;
}

QString serialPortLabel(const QString &portId)
{
    if (portId.isEmpty())
        return QStringLiteral("未选择");
    const SerialPortEntry entry = AppSettings::instance()->serialPortById(portId);
    if (!entry.id.isEmpty())
        return entry.displayText();
    return portId;
}

QString nodeTitleById(FlowScene *scene, const QHash<QString, FlowGraphNode> &nodes, const QString &nodeId)
{
    if (nodeId.isEmpty())
        return QString();
    if (scene) {
        if (FlowNodeItem *item = scene->nodeById(nodeId))
            return item->title();
    }
    if (nodes.contains(nodeId))
        return nodes.value(nodeId).title;
    return QStringLiteral("节点 %1").arg(nodeId.left(8));
}

QString upstreamValue(const FlowNodePortContext &ctx, const QString &sourceNodeId)
{
    if (sourceNodeId.isEmpty())
        return QString();
    const QJsonObject runtime = ctx.runtimeOutputs.value(sourceNodeId);
    if (runtime.contains(QStringLiteral("value")))
        return runtime.value(QStringLiteral("value")).toVariant().toString();
    if (ctx.runtimeContext.contains(QStringLiteral("out_") + sourceNodeId))
        return ctx.runtimeContext.value(QStringLiteral("out_") + sourceNodeId).toString();
    return QString();
}

void appendUpstreamInputs(QJsonObject *inputs, const FlowNodePortContext &ctx, const QString &sourceNodeId,
                          const QString &prefix = QStringLiteral("upstream"))
{
    if (sourceNodeId.isEmpty())
        return;
    put(inputs, prefix + QStringLiteral(".nodeId"), sourceNodeId);
    put(inputs, prefix + QStringLiteral(".title"), nodeTitleById(ctx.scene, ctx.nodes, sourceNodeId));
    const QString value = upstreamValue(ctx, sourceNodeId);
    if (!value.isEmpty())
        put(inputs, prefix + QStringLiteral(".value"), value);
}

void appendPredecessors(QJsonObject *inputs, const FlowNodePortContext &ctx, const QString &nodeId)
{
    QVector<QString> preds;
    if (ctx.scene && ctx.scene->nodeById(nodeId)) {
        for (FlowNodeItem *pred : ctx.scene->predecessorNodes(ctx.scene->nodeById(nodeId)))
            preds.append(pred->nodeId());
    } else if (ctx.predecessors.contains(nodeId)) {
        preds = ctx.predecessors.value(nodeId);
    }

    for (int i = 0; i < preds.size(); ++i) {
        const QString predId = preds.at(i);
        const QString key = QStringLiteral("predecessor.%1").arg(i + 1);
        put(inputs, key + QStringLiteral(".nodeId"), predId);
        put(inputs, key + QStringLiteral(".title"), nodeTitleById(ctx.scene, ctx.nodes, predId));
        const QString value = upstreamValue(ctx, predId);
        if (!value.isEmpty())
            put(inputs, key + QStringLiteral(".value"), value);
    }
}

QJsonObject buildReadPlcInputs(const QJsonObject &config)
{
    QJsonObject inputs;
    const QString varId = config.value(QStringLiteral("variableId")).toString();
    put(&inputs, QStringLiteral("variableId"), varId);
    put(&inputs, QStringLiteral("variableName"), plcVarLabel(varId));
    return inputs;
}

QJsonObject buildWritePlcInputs(const QJsonObject &config)
{
    QJsonObject inputs;
    const QString varId = config.value(QStringLiteral("variableId")).toString();
    put(&inputs, QStringLiteral("variableId"), varId);
    put(&inputs, QStringLiteral("variableName"), plcVarLabel(varId));
    put(&inputs, QStringLiteral("value"),
        describeInputBinding(config, QStringLiteral("value"), FlowNodeType::WritePlc));
    return inputs;
}

QJsonObject buildVisionServerInputs(const QJsonObject &config, const QStringList &extraKeys)
{
    QJsonObject inputs;
    const QString serverId = config.value(QStringLiteral("serverId")).toString();
    put(&inputs, QStringLiteral("serverId"), serverId);
    put(&inputs, QStringLiteral("serverName"), visionServerLabel(serverId));
    for (const QString &key : extraKeys)
        put(&inputs, key, config.value(key).toVariant());
    return inputs;
}

QJsonObject buildSourceNodeInputs(const QJsonObject &config, const FlowNodePortContext &ctx,
                                  const QStringList &extraKeys = {})
{
    QJsonObject inputs;
    for (const QString &key : extraKeys)
        put(&inputs, key, config.value(key).toVariant());

    const QString sourceId = config.value(QStringLiteral("sourceNodeId")).toString();
    if (!sourceId.isEmpty())
        appendUpstreamInputs(&inputs, ctx, sourceId, QStringLiteral("source"));
    return inputs;
}

QJsonObject buildAngleBindingInputs(const QJsonObject &config, FlowNodeType nodeType)
{
    QJsonObject inputs;
    put(&inputs, QStringLiteral("angle"), describeInputBinding(config, QStringLiteral("angle"), nodeType));
    return inputs;
}

QJsonObject buildBranchInputs(const QJsonObject &config, const FlowNodePortContext &ctx, const QString &nodeId)
{
    QJsonObject inputs;
    appendPredecessors(&inputs, ctx, nodeId);

    const QJsonArray branches = config.value(QStringLiteral("branches")).toArray();
    for (int i = 0; i < branches.size(); ++i) {
        const QJsonObject entry = branches.at(i).toObject();
        const QString prefix = QStringLiteral("branch.%1").arg(i + 1);
        put(&inputs, prefix + QStringLiteral(".name"), entry.value(QStringLiteral("name")).toString());
        const QString sourceId = entry.value(QStringLiteral("sourceNodeId")).toString();
        put(&inputs, prefix + QStringLiteral(".sourceNodeId"), sourceId);
        put(&inputs, prefix + QStringLiteral(".sourceTitle"), nodeTitleById(ctx.scene, ctx.nodes, sourceId));
        put(&inputs, prefix + QStringLiteral(".operator"), entry.value(QStringLiteral("operator")).toString());
        put(&inputs, prefix + QStringLiteral(".compareValue"), entry.value(QStringLiteral("compareValue")).toString());
        const QString actual = upstreamValue(ctx, sourceId);
        if (!actual.isEmpty())
            put(&inputs, prefix + QStringLiteral(".actualValue"), actual);
    }
    return inputs;
}

QJsonObject buildSaveImageInputs(const QJsonObject &config, const FlowNodePortContext &ctx)
{
    QJsonObject inputs = buildSourceNodeInputs(config, ctx);
    put(&inputs, QStringLiteral("saveFolder"), config.value(QStringLiteral("saveFolder")).toString());

    const QJsonArray segments = config.value(QStringLiteral("pathSegments")).toArray();
    for (int i = 0; i < segments.size(); ++i) {
        const QJsonObject segment = segments.at(i).toObject();
        const QString prefix = QStringLiteral("pathSegment.%1").arg(i + 1);
        const QString type = segment.value(QStringLiteral("type")).toString();
        put(&inputs, prefix + QStringLiteral(".type"), type);
        if (type == QStringLiteral("fixed"))
            put(&inputs, prefix + QStringLiteral(".value"), segment.value(QStringLiteral("value")).toString());
        else if (type == QStringLiteral("plc"))
            put(&inputs, prefix + QStringLiteral(".variableName"),
                plcVarLabel(segment.value(QStringLiteral("variableId")).toString()));
        else if (type == QStringLiteral("source"))
            put(&inputs, prefix + QStringLiteral(".sourceTitle"),
                nodeTitleById(ctx.scene, ctx.nodes, segment.value(QStringLiteral("sourceNodeId")).toString()));
        else if (type == QStringLiteral("time"))
            put(&inputs, prefix + QStringLiteral(".format"),
                segment.value(QStringLiteral("format")).toString(QStringLiteral("yyyyMMdd_HHmmss")));
    }
    return inputs;
}

QJsonObject buildDisplayViewInputs(const QJsonObject &config, const FlowNodePortContext &ctx)
{
    QJsonObject inputs;
    put(&inputs, QStringLiteral("windowIndex"), config.value(QStringLiteral("windowIndex")).toInt(0) + 1);
    appendUpstreamInputs(&inputs, ctx, config.value(QStringLiteral("sourceNodeId")).toString(),
                         QStringLiteral("matSource"));
    appendUpstreamInputs(&inputs, ctx, config.value(QStringLiteral("boolSourceNodeId")).toString(),
                         QStringLiteral("boolSource"));
    return inputs;
}

QJsonObject buildMotorInputs(const QJsonObject &config, const FlowNodePortContext &, FlowNodeType type)
{
    QJsonObject inputs = buildAngleBindingInputs(config, type);
    const QString portId = config.value(QStringLiteral("serialPortId")).toString();
    put(&inputs, QStringLiteral("serialPortId"), portId);
    put(&inputs, QStringLiteral("serialPortName"), serialPortLabel(portId));
    if (!portId.isEmpty())
        put(&inputs, QStringLiteral("currentAngle"), AppSettings::instance()->motorCurrentAngle(portId));
    put(&inputs, QStringLiteral("speed"), config.value(QStringLiteral("speed")).toDouble(100.0));
    return inputs;
}

QJsonObject defaultOutputSchema(FlowNodeType type, const QJsonObject &config)
{
    QJsonObject outputs;
    switch (type) {
    case FlowNodeType::ReadPlc:
        put(&outputs, QStringLiteral("value"), QString());
        put(&outputs, QStringLiteral("variableId"), config.value(QStringLiteral("variableId")).toString());
        put(&outputs, QStringLiteral("variableName"), plcVarLabel(config.value(QStringLiteral("variableId")).toString()));
        break;
    case FlowNodeType::WritePlc:
        put(&outputs, QStringLiteral("value"), config.value(QStringLiteral("value")).toString());
        put(&outputs, QStringLiteral("variableId"), config.value(QStringLiteral("variableId")).toString());
        break;
    case FlowNodeType::ReadVisionVar:
        put(&outputs, QStringLiteral("value"), QString());
        put(&outputs, QStringLiteral("varName"), config.value(QStringLiteral("varName")).toString());
        put(&outputs, QStringLiteral("valueType"), config.value(QStringLiteral("valueType")).toString());
        break;
    case FlowNodeType::ReadImage:
        put(&outputs, QStringLiteral("value"), QString());
        put(&outputs, QStringLiteral("varName"), config.value(QStringLiteral("varName")).toString(QStringLiteral("image")));
        break;
    case FlowNodeType::VisionProcess:
        put(&outputs, QStringLiteral("value"), QString());
        put(&outputs, QStringLiteral("status"), QStringLiteral("completed"));
        break;
    case FlowNodeType::DisplayView:
        put(&outputs, QStringLiteral("value"), QString());
        put(&outputs, QStringLiteral("varName"), QString());
        put(&outputs, QStringLiteral("windowIndex"), config.value(QStringLiteral("windowIndex")).toInt(0));
        put(&outputs, QStringLiteral("result"), QString());
        break;
    case FlowNodeType::WriteVisionVar:
        put(&outputs, QStringLiteral("value"), config.value(QStringLiteral("value")).toString());
        put(&outputs, QStringLiteral("varName"), config.value(QStringLiteral("varName")).toString());
        break;
    case FlowNodeType::Delay:
        put(&outputs, QStringLiteral("value"), config.value(QStringLiteral("delayMs")).toInt(500));
        break;
    case FlowNodeType::Branch:
        put(&outputs, QStringLiteral("value"), QString());
        put(&outputs, QStringLiteral("branchIndex"), QString());
        put(&outputs, QStringLiteral("branchName"), QString());
        break;
    case FlowNodeType::ConvertAngle:
        put(&outputs, QStringLiteral("value"), QString());
        break;
    case FlowNodeType::HomeAngle:
        put(&outputs, QStringLiteral("value"), QStringLiteral("0"));
        break;
    case FlowNodeType::SaveImage:
        put(&outputs, QStringLiteral("value"), QString());
        put(&outputs, QStringLiteral("path"), QString());
        break;
    default:
        break;
    }
    return outputs;
}

QJsonObject mergeRuntimePorts(const QJsonObject &schema, const QJsonObject &runtime)
{
    QJsonObject merged = schema;
    for (auto it = runtime.constBegin(); it != runtime.constEnd(); ++it) {
        if (!it.value().isUndefined())
            merged.insert(it.key(), it.value());
    }
    return merged;
}

QString htmlEscape(const QString &text)
{
    QString escaped = text;
    escaped.replace(QLatin1Char('&'), QStringLiteral("&amp;"));
    escaped.replace(QLatin1Char('<'), QStringLiteral("&lt;"));
    escaped.replace(QLatin1Char('>'), QStringLiteral("&gt;"));
    return escaped;
}

} // namespace

QJsonObject buildNodeInputMap(FlowNodeType type, const QJsonObject &config, const QString &nodeId,
                              const FlowNodePortContext &ctx)
{
    if (ctx.runtimeInputs.contains(nodeId))
        return ctx.runtimeInputs.value(nodeId);

    QJsonObject inputs;
    appendPredecessors(&inputs, ctx, nodeId);

    switch (type) {
    case FlowNodeType::ReadPlc:
        inputs = buildReadPlcInputs(config);
        break;
    case FlowNodeType::WritePlc:
        inputs = buildWritePlcInputs(config);
        break;
    case FlowNodeType::ReadImage:
        inputs = buildVisionServerInputs(config, {QStringLiteral("varName")});
        break;
    case FlowNodeType::VisionProcess:
        inputs = buildVisionServerInputs(config, {});
        break;
    case FlowNodeType::DisplayView:
        inputs = buildDisplayViewInputs(config, ctx);
        break;
    case FlowNodeType::ReadVisionVar:
        inputs = buildVisionServerInputs(config, {QStringLiteral("varName"), QStringLiteral("valueType")});
        break;
    case FlowNodeType::WriteVisionVar:
        inputs = buildVisionServerInputs(config, {QStringLiteral("varName"), QStringLiteral("valueType")});
        put(&inputs, QStringLiteral("value"),
            describeInputBinding(config, QStringLiteral("value"), FlowNodeType::WriteVisionVar));
        break;
    case FlowNodeType::Delay:
        put(&inputs, QStringLiteral("delayMs"),
            describeInputBinding(config, QStringLiteral("delayMs"), FlowNodeType::Delay));
        break;
    case FlowNodeType::Branch:
        inputs = buildBranchInputs(config, ctx, nodeId);
        break;
    case FlowNodeType::ConvertAngle:
    case FlowNodeType::HomeAngle:
        inputs = buildMotorInputs(config, ctx, type);
        break;
    case FlowNodeType::SaveImage:
        inputs = buildSaveImageInputs(config, ctx);
        break;
    default:
        break;
    }

    return inputs;
}

QJsonObject buildNodeOutputMap(FlowNodeType type, const QJsonObject &config, const QString &nodeId,
                               const FlowNodePortContext &ctx)
{
    QJsonObject schema = defaultOutputSchema(type, config);
    const QJsonObject runtime = ctx.runtimeOutputs.value(nodeId);
    if (!runtime.isEmpty())
        return mergeRuntimePorts(schema, runtime);
    return schema;
}

QJsonObject collectRunnerNodeInputs(const FlowGraphNode &node,
                                    const QHash<QString, FlowGraphNode> &nodes,
                                    const QHash<QString, QVector<QString>> &predecessors,
                                    const QHash<QString, QVariant> &context)
{
    FlowNodePortContext ctx;
    ctx.nodes = nodes;
    ctx.predecessors = predecessors;
    ctx.runtimeContext = context;

    QHash<QString, QJsonObject> runtimeOutputs;
    for (auto it = nodes.constBegin(); it != nodes.constEnd(); ++it) {
        const QJsonObject out = context.value(QStringLiteral("nodeOut_") + it.key()).toJsonObject();
        if (!out.isEmpty())
            runtimeOutputs.insert(it.key(), out);
    }
    ctx.runtimeOutputs = runtimeOutputs;

    return buildNodeInputMap(node.type, node.config, node.id, ctx);
}

QString formatPortMapHtml(const QJsonObject &ports, const QString &emptyHint)
{
    if (ports.isEmpty()) {
        return QStringLiteral("<span style='color:#6a7888;'>%1</span>")
            .arg(htmlEscape(emptyHint.isEmpty() ? QStringLiteral("无") : emptyHint));
    }

    QString html;
    for (auto it = ports.constBegin(); it != ports.constEnd(); ++it) {
        const QString value = it.value().toVariant().toString();
        const QString display = value.isEmpty() ? QStringLiteral("—") : value;
        html += QStringLiteral("<div style='margin-bottom:3px;color:#c8d4e0;font-size:12px;'>"
                               "<span style='color:#8a9aaa;'>%1</span> = %2</div>")
                    .arg(htmlEscape(it.key()), htmlEscape(display));
    }
    return html;
}
