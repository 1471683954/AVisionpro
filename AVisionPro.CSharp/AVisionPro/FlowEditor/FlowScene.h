#ifndef FLOWSCENE_H
#define FLOWSCENE_H

#include <QGraphicsScene>
#include <QHash>
#include <QVector>
#include <QGraphicsPathItem>
#include "FlowNodeTypes.h"

class FlowNodeItem;
class FlowConnectionItem;

struct FlowNodeLink {
    FlowNodeItem *node = nullptr;
    int branchIndex = -1;
};

class FlowScene : public QGraphicsScene
{
    Q_OBJECT

public:
    explicit FlowScene(QObject *parent = nullptr);

    void setReadOnly(bool readOnly);
    bool isReadOnly() const;

    FlowNodeItem *addNode(FlowNodeType type, const QPointF &scenePos);
    bool createConnection(FlowNodeItem *fromNode, FlowNodeItem *toNode);
    void alignBranchConnections(FlowNodeItem *branchNode);
    void removeBranchConnectionAt(FlowNodeItem *branchNode, int rowIndex);
    void trimBranchConnectionsToRowCount(FlowNodeItem *branchNode, int rowCount);
    void setBranchConnectionAt(FlowNodeItem *branchNode, int rowIndex, FlowNodeItem *toNode);
    void deleteNode(FlowNodeItem *node);
    void deleteConnection(FlowConnectionItem *connection);
    void deleteSelectedItems();
    void clearFlow();
    void cancelPendingConnection();
    void startConnectionFrom(FlowNodeItem *node);
    QByteArray exportData() const;
    void importData(const QByteArray &json);

    QVector<FlowNodeItem *> sortedNodesTopDown() const;
    FlowNodeItem *pendingSource() const;
    FlowNodeItem *nodeById(const QString &id) const;
    QVector<FlowNodeItem *> predecessorNodes(FlowNodeItem *node) const;
    QVector<FlowNodeItem *> successorNodes(FlowNodeItem *node) const;
    QVector<FlowNodeLink> outgoingLinks(FlowNodeItem *node) const;

    bool snapToGrid() const;
    void setSnapToGrid(bool enabled);
    static qreal gridSize();

signals:
    void nodeSettingsRequested(FlowNodeItem *node);
    void nodeRunRequested(FlowNodeItem *node);
    void nodeContextMenuRequested(FlowNodeItem *node, const QPoint &screenPos);
    void connectionContextMenuRequested(FlowConnectionItem *connection, const QPoint &screenPos);
    void canvasContextMenuRequested(const QPoint &screenPos);
    void connectionStarted(FlowNodeItem *sourceNode);
    void connectionFinished(bool success, const QString &detail);

protected:
    void mousePressEvent(QGraphicsSceneMouseEvent *event) override;
    void mouseMoveEvent(QGraphicsSceneMouseEvent *event) override;
    void mouseReleaseEvent(QGraphicsSceneMouseEvent *event) override;
    void mouseDoubleClickEvent(QGraphicsSceneMouseEvent *event) override;
    void contextMenuEvent(QGraphicsSceneContextMenuEvent *event) override;
    void drawBackground(QPainter *painter, const QRectF &rect) override;

private:
    void wireNodeSignals(FlowNodeItem *node);
    void setPendingSource(FlowNodeItem *node);
    void updateConnectionPreview(const QPointF &scenePos);
    void clearConnectionPreview();
    FlowNodeItem *nodeAtPort(const QPointF &scenePos, bool inputPort) const;
    FlowNodeItem *findConnectionTarget(const QPointF &scenePos) const;
    QString connectionRejectReason(FlowNodeItem *fromNode, FlowNodeItem *toNode) const;
    void tryFinishPendingConnection(const QPointF &scenePos);
    FlowConnectionItem *connectionAt(const QPointF &scenePos) const;
    bool connectionExists(FlowNodeItem *fromNode, FlowNodeItem *toNode) const;
    void ensureBranchRowCount(FlowNodeItem *branchNode, int minRows);
    int nextAvailableBranchIndex(FlowNodeItem *branchNode);

    bool m_readOnly;
    bool m_draggingConnection;
    bool m_snapToGrid;
    FlowNodeItem *m_pendingSource;
    QGraphicsPathItem *m_connectionPreview;
    QPointF m_previewLastPos;
    QPointF m_connectionPressPos;
    QHash<QString, FlowNodeItem *> m_nodes;
    QVector<FlowConnectionItem *> m_connections;
};

#endif // FLOWSCENE_H
