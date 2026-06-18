#include "FlowConnectionItem.h"
#include "FlowNodeItem.h"

#include <QFont>
#include <QObject>
#include <QPainter>
#include <QPainterPathStroker>
#include <QStyle>
#include <QStyleOptionGraphicsItem>
#include <QTimer>
#include <QtMath>

namespace {

class ConnectionPathUpdater : public QObject
{
public:
    explicit ConnectionPathUpdater(FlowConnectionItem *item)
        : m_item(item)
    {
        m_timer.setSingleShot(true);
        m_timer.setInterval(0);
        connect(&m_timer, &QTimer::timeout, this, [this]() {
            if (m_item)
                m_item->updatePath();
        });
    }

    void watchNode(FlowNodeItem *node)
    {
        if (!node)
            return;
        connect(node, &FlowNodeItem::positionChanged, this, [this]() {
            if (!m_timer.isActive())
                m_timer.start();
        });
    }

    void invalidate()
    {
        m_item = nullptr;
    }

private:
    FlowConnectionItem *m_item;
    QTimer m_timer;
};

} // namespace

FlowConnectionItem::FlowConnectionItem(FlowNodeItem *fromNode, FlowNodeItem *toNode, QGraphicsItem *parent)
    : QGraphicsPathItem(parent)
    , m_fromNode(fromNode)
    , m_toNode(toNode)
    , m_branchIndex(-1)
{
    setFlags(QGraphicsItem::ItemIsSelectable);
    setPen(QPen(QColor(QStringLiteral("#52b8ff")), 2.5));
    setZValue(1);

    auto *updater = new ConnectionPathUpdater(this);
    m_pathUpdater = updater;
    updater->watchNode(m_fromNode);
    updater->watchNode(m_toNode);
    updatePath();
}

FlowConnectionItem::~FlowConnectionItem()
{
    if (auto *updater = dynamic_cast<ConnectionPathUpdater *>(m_pathUpdater)) {
        updater->invalidate();
        delete updater;
        m_pathUpdater = nullptr;
    }
}

QRectF FlowConnectionItem::boundingRect() const
{
    QRectF bounds = path().boundingRect();
    if (!m_arrowHead.isEmpty())
        bounds = bounds.united(m_arrowHead.boundingRect());
    if (m_branchIndex >= 0 && !path().isEmpty()) {
        const QPointF labelPos = path().pointAtPercent(0.35);
        bounds = bounds.united(QRectF(labelPos.x() - 10, labelPos.y() - 10, 20, 20));
    }
    return bounds.adjusted(-6, -6, 6, 6);
}

QPainterPath FlowConnectionItem::shape() const
{
    return m_hitShape.isEmpty() ? path() : m_hitShape;
}

FlowNodeItem *FlowConnectionItem::fromNode() const
{
    return m_fromNode;
}

FlowNodeItem *FlowConnectionItem::toNode() const
{
    return m_toNode;
}

int FlowConnectionItem::branchIndex() const
{
    return m_branchIndex;
}

void FlowConnectionItem::setBranchIndex(int index)
{
    m_branchIndex = index;
}

QPainterPath FlowConnectionItem::buildPath(const QPointF &start, const QPointF &end)
{
    const qreal dy = end.y() - start.y();
    const qreal ctrlOffset = qMax(30.0, qAbs(dy) * 0.45);

    QPainterPath path(start);
    if (dy >= 0) {
        path.cubicTo(QPointF(start.x(), start.y() + ctrlOffset),
                     QPointF(end.x(), end.y() - ctrlOffset),
                     end);
    } else {
        path.cubicTo(QPointF(start.x(), start.y() - ctrlOffset),
                     QPointF(end.x(), end.y() + ctrlOffset),
                     end);
    }
    return path;
}

void FlowConnectionItem::updatePath()
{
    if (!m_fromNode || !m_toNode)
        return;

    const QPointF start = m_fromNode->outputPortScenePos();
    const QPointF end = m_toNode->inputPortScenePos();
    const QPainterPath path = buildPath(start, end);
    prepareGeometryChange();
    setPath(path);

    QPainterPathStroker stroker;
    stroker.setWidth(12.0);
    m_hitShape = stroker.createStroke(path);

    const QLineF line(path.pointAtPercent(0.92), end);
    const double angle = qAtan2(-line.dy(), line.dx());
    const qreal arrowSize = 8.0;
    m_arrowTip = end;
    m_arrowHead.clear();
    m_arrowHead << end
                << QPointF(end.x() - arrowSize * qCos(angle - M_PI / 6),
                           end.y() + arrowSize * qSin(angle - M_PI / 6))
                << QPointF(end.x() - arrowSize * qCos(angle + M_PI / 6),
                           end.y() + arrowSize * qSin(angle + M_PI / 6));
    update();
}

void FlowConnectionItem::paint(QPainter *painter, const QStyleOptionGraphicsItem *option, QWidget *widget)
{
    Q_UNUSED(widget)
    const bool selected = option->state & QStyle::State_Selected;
    const QColor lineColor = selected ? QColor(QStringLiteral("#ffd060")) : QColor(QStringLiteral("#52b8ff"));
    const int lineWidth = selected ? 3 : 2;

    painter->setRenderHint(QPainter::Antialiasing, true);
    painter->setPen(QPen(lineColor, lineWidth));
    painter->setBrush(Qt::NoBrush);
    painter->drawPath(path());

    if (m_branchIndex >= 0) {
        const QPointF labelPos = path().pointAtPercent(0.35);
        const QString label = QString::number(m_branchIndex + 1);
        QFont font = painter->font();
        font.setPixelSize(10);
        font.setBold(true);
        painter->setFont(font);
        const QRectF badge(labelPos.x() - 8, labelPos.y() - 8, 16, 16);
        painter->setPen(Qt::NoPen);
        painter->setBrush(QColor(QStringLiteral("#b8860b")));
        painter->drawEllipse(badge);
        painter->setPen(QColor(QStringLiteral("#ffffff")));
        painter->drawText(badge, Qt::AlignCenter, label);
    }

    if (m_arrowHead.isEmpty())
        return;
    painter->setPen(Qt::NoPen);
    painter->setBrush(lineColor);
    painter->drawPolygon(m_arrowHead);
}
