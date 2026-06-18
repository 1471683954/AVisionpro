#ifndef FLOWCANVASVIEW_H
#define FLOWCANVASVIEW_H

#include <QGraphicsView>
#include <QPoint>
#include <QPointF>

class QRubberBand;

class FlowCanvasView : public QGraphicsView
{
    Q_OBJECT

public:
    static const char kFlowNodeMimeType[];

    explicit FlowCanvasView(QWidget *parent = nullptr);

    void zoomIn();
    void zoomOut();
    void resetZoom();
    void fitContent();
    QPointF viewportCenterScenePos() const;

signals:
    void nodeTypeDropped(int nodeType, const QPointF &scenePos);
    void deleteSelectedRequested();
    void zoomChanged(int percent);

protected:
    void wheelEvent(QWheelEvent *event) override;
    void dragEnterEvent(QDragEnterEvent *event) override;
    void dragMoveEvent(QDragMoveEvent *event) override;
    void dropEvent(QDropEvent *event) override;
    void keyPressEvent(QKeyEvent *event) override;
    void keyReleaseEvent(QKeyEvent *event) override;
    void mousePressEvent(QMouseEvent *event) override;
    void mouseMoveEvent(QMouseEvent *event) override;
    void mouseReleaseEvent(QMouseEvent *event) override;

private:
    void zoomBy(double factor);

    bool m_panning;
    bool m_spacePressed;
    bool m_boxSelecting;
    QPoint m_lastPanPos;
    QPoint m_rubberBandOrigin;
    QRubberBand *m_rubberBand;

    static constexpr double kMinZoom = 0.25;
    static constexpr double kMaxZoom = 3.0;
};

#endif // FLOWCANVASVIEW_H
