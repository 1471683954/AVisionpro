#include "FlowNodeInputBinding.h"
#include "FlowRunner.h"
#include "Settings/AppSettings.h"

#include <QSet>

namespace {

QString contextNodeOutput(const QHash<QString, QVariant> &context, const QString &nodeId,
                          const QString &outputKey)
{
    const QJsonObject outputs = context.value(QStringLiteral("nodeOut_") + nodeId).toJsonObject();
    if (outputs.contains(outputKey))
        return outputs.value(outputKey).toVariant().toString();

    if (outputKey == QStringLiteral("value") && context.contains(QStringLiteral("out_") + nodeId))
        return context.value(QStringLiteral("out_") + nodeId).toString();
    return QString();
}

GlobalVariableType globalTypeFromPortType(FlowPortValueType type)
{
    switch (type) {
    case FlowPortValueType::Bool:
        return GlobalVariableType::Bool;
    case FlowPortValueType::Int:
        return GlobalVariableType::Int;
    case FlowPortValueType::Float:
        return GlobalVariableType::Float;
    default:
        return GlobalVariableType::String;
    }
}

} // namespace

QVector<FlowInputPortDef> bindableInputPorts(FlowNodeType type)
{
    QVector<FlowInputPortDef> ports;
    auto add = [&](const QString &key, FlowPortValueType valueType, const QString &label) {
        FlowInputPortDef def;
        def.key = key;
        def.valueType = valueType;
        def.label = label;
        ports.append(def);
    };

    switch (type) {
    case FlowNodeType::WritePlc:
        add(QStringLiteral("value"), FlowPortValueType::String, QStringLiteral("写入值"));
        break;
    case FlowNodeType::WriteVisionVar:
        add(QStringLiteral("value"), FlowPortValueType::String, QStringLiteral("写入值"));
        break;
    case FlowNodeType::ConvertAngle:
    case FlowNodeType::HomeAngle:
        add(QStringLiteral("angle"), FlowPortValueType::Float, QStringLiteral("角度"));
        break;
    case FlowNodeType::Delay:
        add(QStringLiteral("delayMs"), FlowPortValueType::Int, QStringLiteral("延时(ms)"));
        break;
    default:
        break;
    }
    return ports;
}

QVector<FlowOutputPortDef> outputPortsForNodeType(FlowNodeType type)
{
    QVector<FlowOutputPortDef> ports;
    auto add = [&](const QString &key, FlowPortValueType valueType, const QString &label) {
        FlowOutputPortDef def;
        def.key = key;
        def.valueType = valueType;
        def.label = label;
        ports.append(def);
    };

    switch (type) {
    case FlowNodeType::ReadPlc:
        add(QStringLiteral("value"), FlowPortValueType::String, QStringLiteral("读取值"));
        add(QStringLiteral("variableId"), FlowPortValueType::String, QStringLiteral("变量 ID"));
        break;
    case FlowNodeType::WritePlc:
        add(QStringLiteral("value"), FlowPortValueType::String, QStringLiteral("写入值"));
        break;
    case FlowNodeType::ReadVisionVar:
    case FlowNodeType::ReadImage:
        add(QStringLiteral("value"), FlowPortValueType::String, QStringLiteral("变量值"));
        add(QStringLiteral("varName"), FlowPortValueType::String, QStringLiteral("变量名"));
        break;
    case FlowNodeType::VisionProcess:
        add(QStringLiteral("value"), FlowPortValueType::String, QStringLiteral("处理结果"));
        break;
    case FlowNodeType::DisplayView:
        add(QStringLiteral("value"), FlowPortValueType::String, QStringLiteral("显示变量"));
        add(QStringLiteral("result"), FlowPortValueType::Bool, QStringLiteral("OK/NG"));
        break;
    case FlowNodeType::WriteVisionVar:
        add(QStringLiteral("value"), FlowPortValueType::String, QStringLiteral("写入值"));
        break;
    case FlowNodeType::Delay:
        add(QStringLiteral("value"), FlowPortValueType::Int, QStringLiteral("延时(ms)"));
        break;
    case FlowNodeType::Branch:
        add(QStringLiteral("value"), FlowPortValueType::String, QStringLiteral("命中分支"));
        add(QStringLiteral("branchIndex"), FlowPortValueType::Int, QStringLiteral("分支序号"));
        add(QStringLiteral("branchName"), FlowPortValueType::String, QStringLiteral("分支名称"));
        break;
    case FlowNodeType::ConvertAngle:
    case FlowNodeType::HomeAngle:
        add(QStringLiteral("value"), FlowPortValueType::Float, QStringLiteral("目标角度"));
        break;
    case FlowNodeType::SaveImage:
        add(QStringLiteral("value"), FlowPortValueType::String, QStringLiteral("保存路径"));
        add(QStringLiteral("path"), FlowPortValueType::String, QStringLiteral("路径"));
        break;
    default:
        break;
    }
    return ports;
}

FlowPortValueType outputPortValueType(FlowNodeType nodeType, const QString &outputKey)
{
    for (const FlowOutputPortDef &port : outputPortsForNodeType(nodeType)) {
        if (port.key == outputKey)
            return port.valueType;
    }
    return FlowPortValueType::String;
}

FlowInputBindMode inputBindModeFromString(const QString &text)
{
    if (text == QStringLiteral("upstream"))
        return FlowInputBindMode::Upstream;
    if (text == QStringLiteral("global"))
        return FlowInputBindMode::Global;
    return FlowInputBindMode::Fixed;
}

QString inputBindModeToString(FlowInputBindMode mode)
{
    switch (mode) {
    case FlowInputBindMode::Upstream:
        return QStringLiteral("upstream");
    case FlowInputBindMode::Global:
        return QStringLiteral("global");
    default:
        return QStringLiteral("fixed");
    }
}

QJsonObject inputBindingForKey(const QJsonObject &config, const QString &inputKey)
{
    return config.value(QStringLiteral("inputBindings")).toObject().value(inputKey).toObject();
}

void setInputBinding(QJsonObject *config, const QString &inputKey, const QJsonObject &binding)
{
    if (!config)
        return;
    QJsonObject bindings = config->value(QStringLiteral("inputBindings")).toObject();
    if (binding.isEmpty())
        bindings.remove(inputKey);
    else
        bindings.insert(inputKey, binding);
    if (bindings.isEmpty())
        config->remove(QStringLiteral("inputBindings"));
    else
        config->insert(QStringLiteral("inputBindings"), bindings);
}

QJsonObject makeFixedInputBinding(const QString &value)
{
    QJsonObject binding;
    binding[QStringLiteral("mode")] = inputBindModeToString(FlowInputBindMode::Fixed);
    binding[QStringLiteral("fixedValue")] = value;
    return binding;
}

QJsonObject makeUpstreamInputBinding(const QString &sourceNodeId, const QString &outputKey)
{
    QJsonObject binding;
    binding[QStringLiteral("mode")] = inputBindModeToString(FlowInputBindMode::Upstream);
    binding[QStringLiteral("sourceNodeId")] = sourceNodeId;
    binding[QStringLiteral("outputKey")] = outputKey.isEmpty() ? QStringLiteral("value") : outputKey;
    return binding;
}

QJsonObject makeGlobalInputBinding(const QString &globalVarId)
{
    QJsonObject binding;
    binding[QStringLiteral("mode")] = inputBindModeToString(FlowInputBindMode::Global);
    binding[QStringLiteral("globalVarId")] = globalVarId;
    return binding;
}

bool isValidPredecessorBinding(const QString &nodeId, const QString &sourceNodeId,
                               const QHash<QString, QVector<QString>> &predecessors)
{
    if (nodeId.isEmpty() || sourceNodeId.isEmpty() || nodeId == sourceNodeId)
        return false;

    QSet<QString> visited;
    QVector<QString> queue = predecessors.value(nodeId);
    while (!queue.isEmpty()) {
        const QString current = queue.takeFirst();
        if (current == sourceNodeId)
            return true;
        if (visited.contains(current))
            continue;
        visited.insert(current);
        queue.append(predecessors.value(current));
    }
    return false;
}

void migrateLegacyInputBindings(FlowNodeType type, QJsonObject *config)
{
    if (!config || !config->value(QStringLiteral("inputBindings")).toObject().isEmpty())
        return;

    switch (type) {
    case FlowNodeType::WritePlc:
    case FlowNodeType::WriteVisionVar:
        if (config->contains(QStringLiteral("value"))) {
            setInputBinding(config, QStringLiteral("value"),
                            makeFixedInputBinding(config->value(QStringLiteral("value")).toString()));
        }
        break;
    case FlowNodeType::ConvertAngle:
    case FlowNodeType::HomeAngle: {
        const QString sourceId = config->value(QStringLiteral("sourceNodeId")).toString().trimmed();
        if (!sourceId.isEmpty()) {
            setInputBinding(config, QStringLiteral("angle"),
                            makeUpstreamInputBinding(sourceId, QStringLiteral("value")));
        } else if (config->contains(QStringLiteral("angle"))) {
            setInputBinding(config, QStringLiteral("angle"),
                            makeFixedInputBinding(
                                QString::number(config->value(QStringLiteral("angle")).toDouble(0.0))));
        }
        break;
    }
    case FlowNodeType::Delay:
        if (config->contains(QStringLiteral("delayMs"))) {
            setInputBinding(config, QStringLiteral("delayMs"),
                            makeFixedInputBinding(
                                QString::number(config->value(QStringLiteral("delayMs")).toInt(500))));
        }
        break;
    default:
        break;
    }
}

QString resolveInputBindingValue(const QJsonObject &config, const QString &inputKey,
                                 FlowPortValueType expectedType, const QString &nodeId,
                                 const QHash<QString, FlowGraphNode> &nodes,
                                 const QHash<QString, QVector<QString>> &predecessors,
                                 const QHash<QString, QVariant> &context,
                                 bool *ok, QString *errorMessage)
{
    if (ok)
        *ok = false;

    QJsonObject workingConfig = config;
    FlowNodeType nodeType = FlowNodeType::Delay;
    if (nodes.contains(nodeId))
        nodeType = nodes.value(nodeId).type;
    migrateLegacyInputBindings(nodeType, &workingConfig);

    QJsonObject binding = inputBindingForKey(workingConfig, inputKey);
    if (binding.isEmpty()) {
        if (inputKey == QStringLiteral("value") && workingConfig.contains(QStringLiteral("value"))) {
            if (ok)
                *ok = true;
            return workingConfig.value(QStringLiteral("value")).toString();
        }
        if (inputKey == QStringLiteral("angle") && workingConfig.contains(QStringLiteral("angle"))) {
            if (ok)
                *ok = true;
            return QString::number(workingConfig.value(QStringLiteral("angle")).toDouble(0.0));
        }
        if (inputKey == QStringLiteral("delayMs") && workingConfig.contains(QStringLiteral("delayMs"))) {
            if (ok)
                *ok = true;
            return QString::number(workingConfig.value(QStringLiteral("delayMs")).toInt(500));
        }
        if (errorMessage)
            *errorMessage = QStringLiteral("输入 %1 未配置绑定").arg(inputKey);
        return QString();
    }

    const FlowInputBindMode mode = inputBindModeFromString(binding.value(QStringLiteral("mode")).toString());

    if (mode == FlowInputBindMode::Fixed) {
        const QString value = binding.value(QStringLiteral("fixedValue")).toVariant().toString();
        QString typeError;
        if (!validateGlobalVariableValue(globalTypeFromPortType(expectedType), value, &typeError)) {
            if (errorMessage)
                *errorMessage = typeError;
            return QString();
        }
        if (ok)
            *ok = true;
        return normalizeGlobalVariableValue(globalTypeFromPortType(expectedType), value);
    }

    if (mode == FlowInputBindMode::Global) {
        const QString globalVarId = binding.value(QStringLiteral("globalVarId")).toString();
        const GlobalVariableEntry entry = AppSettings::instance()->globalVariableById(globalVarId);
        if (entry.id.isEmpty()) {
            if (errorMessage)
                *errorMessage = QStringLiteral("全局变量不存在");
            return QString();
        }
        const FlowPortValueType globalType = flowPortValueTypeFromGlobal(entry.dataType);
        if (!flowPortValueTypesCompatible(expectedType, globalType)) {
            if (errorMessage)
                *errorMessage = QStringLiteral("全局变量类型 %1 与输入类型 %2 不匹配")
                                    .arg(flowPortValueTypeName(globalType), flowPortValueTypeName(expectedType));
            return QString();
        }
        if (ok)
            *ok = true;
        return entry.value;
    }

    const QString sourceNodeId = binding.value(QStringLiteral("sourceNodeId")).toString();
    const QString outputKey = binding.value(QStringLiteral("outputKey")).toString(QStringLiteral("value"));
    if (sourceNodeId.isEmpty()) {
        if (errorMessage)
            *errorMessage = QStringLiteral("未选择上游节点");
        return QString();
    }

    if (!nodeId.isEmpty() && !isValidPredecessorBinding(nodeId, sourceNodeId, predecessors)) {
        if (errorMessage)
            *errorMessage = QStringLiteral("绑定节点不是当前模块的上游前节点");
        return QString();
    }

    const FlowGraphNode sourceNode = nodes.value(sourceNodeId);
    if (sourceNode.id.isEmpty()) {
        if (errorMessage)
            *errorMessage = QStringLiteral("上游节点不存在");
        return QString();
    }

    const FlowPortValueType sourceType = outputPortValueType(sourceNode.type, outputKey);
    if (!flowPortValueTypesCompatible(expectedType, sourceType)) {
        if (errorMessage)
            *errorMessage = QStringLiteral("上游输出 %1(%2) 与输入类型 %3 不匹配")
                                .arg(outputKey, flowPortValueTypeName(sourceType),
                                     flowPortValueTypeName(expectedType));
        return QString();
    }

    const QString value = contextNodeOutput(context, sourceNodeId, outputKey);
    if (value.isEmpty()) {
        if (errorMessage)
            *errorMessage = QStringLiteral("上游节点 %1 的输出 %2 暂无值")
                                .arg(sourceNode.title, outputKey);
        return QString();
    }

    if (ok)
        *ok = true;
    return value;
}

QString describeInputBinding(const QJsonObject &config, const QString &inputKey, FlowNodeType nodeType)
{
    QJsonObject working = config;
    migrateLegacyInputBindings(nodeType, &working);

    QJsonObject binding = inputBindingForKey(working, inputKey);
    if (binding.isEmpty()) {
        if (inputKey == QStringLiteral("value"))
            return working.value(QStringLiteral("value")).toString();
        if (inputKey == QStringLiteral("angle"))
            return QString::number(working.value(QStringLiteral("angle")).toDouble(0.0));
        if (inputKey == QStringLiteral("delayMs"))
            return QString::number(working.value(QStringLiteral("delayMs")).toInt(500));
        return QString();
    }

    const FlowInputBindMode mode = inputBindModeFromString(binding.value(QStringLiteral("mode")).toString());
    if (mode == FlowInputBindMode::Fixed)
        return binding.value(QStringLiteral("fixedValue")).toVariant().toString();

    if (mode == FlowInputBindMode::Global) {
        const GlobalVariableEntry entry = AppSettings::instance()->globalVariableById(
            binding.value(QStringLiteral("globalVarId")).toString());
        if (entry.id.isEmpty())
            return QStringLiteral("(全局变量已删除)");
        return QStringLiteral("全局:%1").arg(entry.name);
    }

    const QString outputKey = binding.value(QStringLiteral("outputKey")).toString(QStringLiteral("value"));
    return QStringLiteral("上游:%1.%2").arg(binding.value(QStringLiteral("sourceNodeId")).toString(), outputKey);
}
