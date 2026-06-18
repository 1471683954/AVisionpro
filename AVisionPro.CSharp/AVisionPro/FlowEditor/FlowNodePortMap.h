#ifndef FLOWNODEPORTMAP_H
#define FLOWNODEPORTMAP_H

#include <QHash>
#include <QJsonObject>
#include <QVariant>
#include <QVector>

#include "FlowNodeTypes.h"

class FlowNodeItem;
class FlowScene;

struct FlowGraphNode;

struct FlowNodePortContext {
    QHash<QString, FlowGraphNode> nodes;
    QHash<QString, QVector<QString>> predecessors;
    QHash<QString, QVariant> runtimeContext;
    QHash<QString, QJsonObject> runtimeInputs;
    QHash<QString, QJsonObject> runtimeOutputs;
    FlowScene *scene = nullptr;
};

QJsonObject buildNodeInputMap(FlowNodeType type, const QJsonObject &config, const QString &nodeId,
                              const FlowNodePortContext &ctx);
QJsonObject buildNodeOutputMap(FlowNodeType type, const QJsonObject &config, const QString &nodeId,
                               const FlowNodePortContext &ctx);

QJsonObject collectRunnerNodeInputs(const FlowGraphNode &node,
                                      const QHash<QString, FlowGraphNode> &nodes,
                                      const QHash<QString, QVector<QString>> &predecessors,
                                      const QHash<QString, QVariant> &context);

QString formatPortMapHtml(const QJsonObject &ports, const QString &emptyHint = QString());

#endif // FLOWNODEPORTMAP_H
