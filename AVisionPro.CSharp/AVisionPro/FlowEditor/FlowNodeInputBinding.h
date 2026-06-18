#ifndef FLOWNODEINPUTBINDING_H
#define FLOWNODEINPUTBINDING_H

#include <QHash>
#include <QJsonObject>
#include <QString>
#include <QVariant>
#include <QVector>

#include "FlowNodeTypes.h"
#include "FlowRunner.h"
#include "Settings/GlobalVariableEntry.h"

enum class FlowPortValueType {
    Bool = 0,
    Int,
    Float,
    String
};

enum class FlowInputBindMode {
    Fixed = 0,
    Upstream,
    Global
};

struct FlowInputPortDef {
    QString key;
    FlowPortValueType valueType = FlowPortValueType::String;
    QString label;
};

struct FlowOutputPortDef {
    QString key;
    FlowPortValueType valueType = FlowPortValueType::String;
    QString label;
};

inline QString flowPortValueTypeName(FlowPortValueType type)
{
    switch (type) {
    case FlowPortValueType::Bool:
        return QStringLiteral("Bool");
    case FlowPortValueType::Int:
        return QStringLiteral("Int");
    case FlowPortValueType::Float:
        return QStringLiteral("Float");
    default:
        return QStringLiteral("String");
    }
}

inline FlowPortValueType flowPortValueTypeFromGlobal(GlobalVariableType type)
{
    switch (type) {
    case GlobalVariableType::Bool:
        return FlowPortValueType::Bool;
    case GlobalVariableType::Int:
        return FlowPortValueType::Int;
    case GlobalVariableType::Float:
        return FlowPortValueType::Float;
    default:
        return FlowPortValueType::String;
    }
}

inline bool flowPortValueTypesCompatible(FlowPortValueType expected, FlowPortValueType actual)
{
    return expected == actual;
}

QVector<FlowInputPortDef> bindableInputPorts(FlowNodeType type);
QVector<FlowOutputPortDef> outputPortsForNodeType(FlowNodeType type);
FlowPortValueType outputPortValueType(FlowNodeType nodeType, const QString &outputKey);

FlowInputBindMode inputBindModeFromString(const QString &text);
QString inputBindModeToString(FlowInputBindMode mode);

QJsonObject inputBindingForKey(const QJsonObject &config, const QString &inputKey);
void setInputBinding(QJsonObject *config, const QString &inputKey, const QJsonObject &binding);
QJsonObject makeFixedInputBinding(const QString &value);
QJsonObject makeUpstreamInputBinding(const QString &sourceNodeId, const QString &outputKey);
QJsonObject makeGlobalInputBinding(const QString &globalVarId);

void migrateLegacyInputBindings(FlowNodeType type, QJsonObject *config);

QString resolveInputBindingValue(const QJsonObject &config, const QString &inputKey,
                                 FlowPortValueType expectedType, const QString &nodeId,
                                 const QHash<QString, FlowGraphNode> &nodes,
                                 const QHash<QString, QVector<QString>> &predecessors,
                                 const QHash<QString, QVariant> &context,
                                 bool *ok = nullptr, QString *errorMessage = nullptr);

bool isValidPredecessorBinding(const QString &nodeId, const QString &sourceNodeId,
                               const QHash<QString, QVector<QString>> &predecessors);

QString describeInputBinding(const QJsonObject &config, const QString &inputKey,
                             FlowNodeType nodeType = FlowNodeType::Delay);

#endif // FLOWNODEINPUTBINDING_H
