#include "FlowCanvasView.h"

#include <QDragEnterEvent>
#include <QDragMoveEvent>
#include <QDropEvent>
#include <QKeyEvent>
#include <QMimeData>
#include <QMouseEvent>
#include <QPainterPath>
#include <QRubberBand>
#include <QScrollBar>
#include <QWheelEvent>

const char FlowCanvasView::kFlowNodeMimeType[] = "application/x-flow-node-type";
constexpr double FlowCanvasView::kMinZoom;
constexpr double FlowCanvasView::kMaxZoom;

FlowCanvasView::FlowCanvasView(QWidget *parent)
    : QGraphicsView(parent)
    , m_panning(false)
    , m_spacePressed(false)
    , m_boxSelecting(false)
    , m_rubberBand(new QRubberBand(QRubberBand::Rectangle, this))
{
    m_rubberBand->hide();
    setObjectName(QStringLiteral("flowCanvasView"));
    setRenderHint(QPainter::Antialiasing, true);
    setRenderHint(QPainter::SmoothPixmapTransform, true);
    setViewportUpdateMode(QGraphicsView::SmartViewportUpdate);
    setOptimizationFlags(QGraphicsView::DontSavePainterState);
    setDragMode(QGraphicsView::RubberBandDrag);
    setRubberBandSelectionMode(Qt::IntersectsItemBoundingRect);
    setTransformationAnchor(QGraphicsView::AnchorUnderMouse);
    setResizeAnchor(QGraphicsView::AnchorViewCenter);
    setAcceptDrops(true);
    setFocusPolicy(Qt::StrongFocus);
    setHorizontalScrollBarPolicy(Qt::ScrollBarAsNeeded);
    setVerticalScrollBarPolicy(Qt::ScrollBarAsNeeded);
}

void FlowCanvasView::zoomBy(double factor)
{
    const double current = transform().m11();
    const double next = qBound(kMinZoom, current * factor, kMaxZoom);
    if (qFuzzyCompare(next, current))
        return;

    const double applied = next / current;
    scale(applied, applied);
    emit zoomChanged(static_cast<int>(next * 100));
}

void FlowCanvasView::zoomIn()
{
    zoomBy(1.15);
}

void FlowCanvasView::zoomOut()
{
    zoomBy(1.0 / 1.15);
}

void FlowCanvasView::resetZoom()
{
    resetTransform();
    emit zoomChanged(100);
}

void FlowCanvasView::fitContent()
{
    if (!scene()) {
        resetZoom();
        return;
    }

    const QRectF bounds = scene()->itemsBoundingRect();
    if (bounds.isNull() || bounds.isEmpty()) {
        resetTransform();
        centerOn(0, 0);
        emit zoomChanged(100);
        return;
    }

    fitInView(bounds.adjusted(-100, -100, 100, 100), Qt::KeepAspectRatio);

    const double current = transform().m11();
    if (current < kMinZoom) {
        resetTransform();
        scale(kMinZoom, kMinZoom);
        centerOn(bounds.center());
    } else if (current > kMaxZoom) {
        resetTransform();
        scale(kMaxZoom, kMaxZoom);
        centerOn(bounds.center());
    }

    emit zoomChanged(static_cast<int>(transform().m11() * 100));
}

QPointF FlowCanvasView::viewportCenterScenePos() const
{
    return mapToScene(viewport()->rect().center());
}

void FlowCanvasView::wheelEvent(QWheelEvent *event)
{
    zoomBy(event->delta() > 0 ? 1.12 : 1.0 / 1.12);
    event->accept();
}

void FlowCanvasView::dragEnterEvent(QDragEnterEvent *event)
{
    if (event->mimeData()->hasFormat(kFlowNodeMimeType))
        event->acceptProposedAction();
}

void FlowCanvasView::dragMoveEvent(QDragMoveEvent *event)
{
    if (event->mimeData()->hasFormat(kFlowNodeMimeType))
        event->acceptProposedAction();
}

void FlowCanvasView::dropEvent(QDropEvent *event)
{
    if (!event->mimeData()->hasFormat(kFlowNodeMimeType))
        return;

    const int nodeType = event->mimeData()->data(kFlowNodeMimeType).toInt();
    emit nodeTypeDropped(nodeType, mapToScene(event->pos()));
    event->acceptProposedAction();
}

void FlowCanvasView::keyPressEvent(QKeyEvent *event)
{
    if (event->key() == Qt::Key_Delete || event->key() == Qt::Key_Backspace) {
        emit deleteSelectedRequested();
        event->accept();
        return;
    }

    if (event->key() == Qt::Key_Space && !m_spacePressed) {
        m_spacePressed = true;
        if (!m_panning)
            setCursor(Qt::OpenHandCursor);
        event->accept();
        return;
    }

    QGraphicsView::keyPressEvent(event);
}

void FlowCanvasView::keyReleaseEvent(QKeyEvent *event)
{
    if (event->key() == Qt::Key_Space) {
        m_spacePressed = false;
        if (!m_panning)
            unsetCursor();
        event->accept();
        return;
    }
    QGraphicsView::keyReleaseEvent(event);
}

void FlowCanvasView::mousePressEvent(QMouseEvent *event)
{
    if (event->button() == Qt::MiddleButton
        || (event->button() == Qt::LeftButton && m_spacePressed)) {
        m_panning = true;
        m_lastPanPos = event->pos();
        setCursor(Qt::ClosedHandCursor);
        event->accept();
        return;
    }

    setFocus();
    if (event->button() == Qt::LeftButton && (event->modifiers() & Qt::ShiftModifier)) {
        m_boxSelecting = true;
        m_rubberBandOrigin = event->pos();
        m_rubberBand->setGeometry(QRect(m_rubberBandOrigin, QSize()));
        m_rubberBand->show();
        event->accept();
        return;
    }

    QGraphicsView::mousePressEvent(event);
}

void FlowCanvasView::mouseMoveEvent(QMouseEvent *event)
{
    if (m_boxSelecting) {
        m_rubberBand->setGeometry(QRect(m_rubberBandOrigin, event->pos()).normalized());
        event->accept();
        return;
    }

    if (m_panning) {
        const QPoint delta = event->pos() - m_lastPanPos;
        m_lastPanPos = event->pos();
        horizontalScrollBar()->setValue(horizontalScrollBar()->value() - delta.x());
        verticalScrollBar()->setValue(verticalScrollBar()->value() - delta.y());
        event->accept();
        return;
    }
    QGraphicsView::mouseMoveEvent(event);
}

void FlowCanvasView::mouseReleaseEvent(QMouseEvent *event)
{
    if (m_boxSelecting && event->button() == Qt::LeftButton) {
        m_boxSelecting = false;
        m_rubberBand->hide();

        const QRect rubberRect = m_rubberBand->geometry();
        if (scene() && rubberRect.width() > 2 && rubberRect.height() > 2) {
            QPainterPath area;
            area.addPolygon(mapToScene(rubberRect));
            if (!(event->modifiers() & Qt::ControlModifier))
                scene()->clearSelection();
            scene()->setSelectionArea(area, Qt::IntersectsItemBoundingRect);
        }
        event->accept();
        return;
    }

    if (m_panning
        && (event->button() == Qt::MiddleButton
            || (event->button() == Qt::LeftButton && m_spacePressed))) {
        m_panning = false;
        setCursor(m_spacePressed ? Qt::OpenHandCursor : Qt::ArrowCursor);
        event->accept();
        return;
    }
    QGraphicsView::mouseReleaseEvent(event);
}
