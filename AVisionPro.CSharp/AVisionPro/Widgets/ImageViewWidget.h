#ifndef IMAGEVIEWWIDGET_H
#define IMAGEVIEWWIDGET_H

#include <QWidget>
#include <QPixmap>

enum class ImageResultState {
    None,
    Ok,
    Ng
};

class ImageViewWidget : public QWidget
{
    Q_OBJECT

public:
    explicit ImageViewWidget(QWidget *parent = nullptr);

    void setImage(const QPixmap &pixmap, bool resetView = true);
    void setResultState(ImageResultState state);
    ImageResultState resultState() const;
    void clearImage();
    void fitToWindow();
    void actualSize();
    void zoomIn();
    void zoomOut();
    void resetView();

    double scaleFactor() const;
    bool hasImage() const;

signals:
    void scaleChanged(double scale);

protected:
    void paintEvent(QPaintEvent *event) override;
    void wheelEvent(QWheelEvent *event) override;
    void mousePressEvent(QMouseEvent *event) override;
    void mouseMoveEvent(QMouseEvent *event) override;
    void mouseReleaseEvent(QMouseEvent *event) override;
    void mouseDoubleClickEvent(QMouseEvent *event) override;
    void resizeEvent(QResizeEvent *event) override;

private:
    void updateScaledPixmap();
    void zoomAt(const QPointF &widgetPos, double factor);
    QPointF imagePointAt(const QPointF &widgetPos) const;

    QPixmap m_sourcePixmap;
    QPixmap m_scaledPixmap;
    double m_scale;
    QPointF m_offset;
    bool m_dragging;
    QPointF m_lastDragPos;
    bool m_hasImage;
    bool m_userAdjusted;
    ImageResultState m_resultState;
};

#endif // IMAGEVIEWWIDGET_H
