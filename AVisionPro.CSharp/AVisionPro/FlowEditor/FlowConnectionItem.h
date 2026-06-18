#ifndef FLOWCONNECTIONITEM_H
#define FLOWCONNECTIONITEM_H

#include <QGraphicsPathItem>

class FlowNodeItem;

class FlowConnectionItem : public QGraphicsPathItem
{
public:
    FlowConnectionItem(FlowNodeItem *fromNode, FlowNodeItem *toNode, QGraphicsItem *parent = nullptr);
    ~FlowConnectionItem() override;

    FlowNodeItem *fromNode() const;
    FlowNodeItem *toNode() const;
    int branchIndex() const;
    void setBranchIndex(int index);
    void updatePath();
    static QPainterPath buildPath(const QPointF &start, const QPointF &end);

    QRectF boundingRect() const override;
    QPainterPath shape() const override;
    void paint(QPainter *painter, const QStyleOptionGraphicsItem *option, QWidget *widget) override;

private:
    FlowNodeItem *m_fromNode;
    FlowNodeItem *m_toNode;
    int m_branchIndex;
    QPointF m_arrowTip;
    QPolygonF m_arrowHead;
    QPainterPath m_hitShape;
    QObject *m_pathUpdater = nullptr;
};

#endif // FLOWCONNECTIONITEM_H
