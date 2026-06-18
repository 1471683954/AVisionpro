#include "ImageViewWidget.h"

#include <QFont>
#include <QMouseEvent>
#include <QPainter>
#include <QResizeEvent>
#include <QWheelEvent>
#include <QtMath>

namespace {
constexpr double kMinScale = 0.05;
constexpr double kMaxScale = 32.0;
constexpr double kZoomStep = 1.15;
}

ImageViewWidget::ImageViewWidget(QWidget *parent)
    : QWidget(parent)
    , m_scale(1.0)
    , m_offset(0, 0)
    , m_dragging(false)
    , m_hasImage(false)
    , m_userAdjusted(false)
    , m_resultState(ImageResultState::None)
{
    setObjectName(QStringLiteral("imageView"));
    setMinimumSize(200, 200);
    setMouseTracking(true);
    setFocusPolicy(Qt::StrongFocus);
    setSizePolicy(QSizePolicy::Expanding, QSizePolicy::Expanding);
}

void ImageViewWidget::setImage(const QPixmap &pixmap, bool resetView)
{
    m_sourcePixmap = pixmap;
    m_hasImage = !m_sourcePixmap.isNull();
    if (resetView || !m_userAdjusted) {
        m_userAdjusted = false;
        updateScaledPixmap();
        fitToWindow();
        return;
    }

    updateScaledPixmap();
    update();
}

void ImageViewWidget::setResultState(ImageResultState state)
{
    if (m_resultState == state)
        return;
    m_resultState = state;
    update();
}

ImageResultState ImageViewWidget::resultState() const
{
    return m_resultState;
}

void ImageViewWidget::clearImage()
{
    m_sourcePixmap = QPixmap();
    m_scaledPixmap = QPixmap();
    m_hasImage = false;
    m_scale = 1.0;
    m_offset = QPointF(0, 0);
    m_userAdjusted = false;
    m_resultState = ImageResultState::None;
    update();
}

void ImageViewWidget::fitToWindow()
{
    if (!m_hasImage || m_sourcePixmap.isNull())
        return;

    const double sx = static_cast<double>(width()) / m_sourcePixmap.width();
    const double sy = static_cast<double>(height()) / m_sourcePixmap.height();
    m_scale = qMin(sx, sy);
    m_scale = qBound(kMinScale, m_scale, kMaxScale);

    const QSizeF displaySize(m_sourcePixmap.width() * m_scale, m_sourcePixmap.height() * m_scale);
    m_offset = QPointF((width() - displaySize.width()) / 2.0, (height() - displaySize.height()) / 2.0);
    updateScaledPixmap();
    emit scaleChanged(m_scale);
    update();
}

void ImageViewWidget::actualSize()
{
    if (!m_hasImage)
        return;

    m_scale = 1.0;
    m_offset = QPointF((width() - m_sourcePixmap.width()) / 2.0,
                       (height() - m_sourcePixmap.height()) / 2.0);
    m_userAdjusted = true;
    updateScaledPixmap();
    emit scaleChanged(m_scale);
    update();
}

void ImageViewWidget::zoomIn()
{
    if (!m_hasImage)
        return;
    zoomAt(rect().center(), kZoomStep);
}

void ImageViewWidget::zoomOut()
{
    if (!m_hasImage)
        return;
    zoomAt(rect().center(), 1.0 / kZoomStep);
}

void ImageViewWidget::resetView()
{
    m_userAdjusted = false;
    fitToWindow();
}

double ImageViewWidget::scaleFactor() const
{
    return m_scale;
}

bool ImageViewWidget::hasImage() const
{
    return m_hasImage;
}

void ImageViewWidget::paintEvent(QPaintEvent * /*event*/)
{
    QPainter painter(this);

    QColor background = palette().color(QPalette::Window);
    if (m_resultState == ImageResultState::Ok)
        background = QColor(QStringLiteral("#1a2e24"));
    else if (m_resultState == ImageResultState::Ng)
        background = QColor(QStringLiteral("#2e1a1a"));
    painter.fillRect(rect(), background);

    if (!m_hasImage || m_scaledPixmap.isNull()) {
        painter.setPen(QColor(QStringLiteral("#6a7a8a")));
        painter.drawText(rect(), Qt::AlignCenter,
                         QStringLiteral("暂无图像\n滚轮缩放 · 拖拽平移 · 双击适应窗口"));
    } else {
        painter.setRenderHint(QPainter::SmoothPixmapTransform, m_scale < 1.0 || m_scale > 1.0);
        painter.drawPixmap(m_offset.toPoint(), m_scaledPixmap);
    }

    if (m_resultState == ImageResultState::None)
        return;

    const QColor borderColor = m_resultState == ImageResultState::Ok
        ? QColor(QStringLiteral("#2ecc71"))
        : QColor(QStringLiteral("#e74c3c"));
    const QColor badgeBg = m_resultState == ImageResultState::Ok
        ? QColor(QStringLiteral("#27ae60"))
        : QColor(QStringLiteral("#c0392b"));
    const QString badgeText = m_resultState == ImageResultState::Ok
        ? QStringLiteral("OK")
        : QStringLiteral("NG");

    QPen borderPen(borderColor, 4);
    painter.setPen(borderPen);
    painter.setBrush(Qt::NoBrush);
    painter.drawRect(rect().adjusted(2, 2, -3, -3));

    const int badgeWidth = 96;
    const int badgeHeight = 48;
    const QRect badgeRect(width() - badgeWidth - 12, 12, badgeWidth, badgeHeight);

    painter.setPen(Qt::NoPen);
    painter.setBrush(badgeBg);
    painter.drawRoundedRect(badgeRect, 8, 8);

    QFont badgeFont = painter.font();
    badgeFont.setBold(true);
    badgeFont.setPointSize(18);
    painter.setFont(badgeFont);
    painter.setPen(Qt::white);
    painter.drawText(badgeRect, Qt::AlignCenter, badgeText);
}

void ImageViewWidget::wheelEvent(QWheelEvent *event)
{
    if (!m_hasImage) {
        event->ignore();
        return;
    }

    const double factor = event->delta() > 0 ? kZoomStep : 1.0 / kZoomStep;
    zoomAt(event->pos(), factor);
    m_userAdjusted = true;
    event->accept();
}

void ImageViewWidget::mousePressEvent(QMouseEvent *event)
{
    if (!m_hasImage || event->button() != Qt::LeftButton) {
        QWidget::mousePressEvent(event);
        return;
    }

    m_dragging = true;
    m_lastDragPos = event->pos();
    setCursor(Qt::ClosedHandCursor);
    event->accept();
}

void ImageViewWidget::mouseMoveEvent(QMouseEvent *event)
{
    if (!m_dragging) {
        if (m_hasImage)
            setCursor(Qt::OpenHandCursor);
        QWidget::mouseMoveEvent(event);
        return;
    }

    const QPointF delta = event->pos() - m_lastDragPos;
    m_offset += delta;
    m_lastDragPos = event->pos();
    m_userAdjusted = true;
    update();
    event->accept();
}

void ImageViewWidget::mouseReleaseEvent(QMouseEvent *event)
{
    if (event->button() == Qt::LeftButton && m_dragging) {
        m_dragging = false;
        setCursor(m_hasImage ? Qt::OpenHandCursor : Qt::ArrowCursor);
        event->accept();
        return;
    }
    QWidget::mouseReleaseEvent(event);
}

void ImageViewWidget::mouseDoubleClickEvent(QMouseEvent *event)
{
    if (event->button() == Qt::LeftButton && m_hasImage) {
        resetView();
        event->accept();
        return;
    }
    QWidget::mouseDoubleClickEvent(event);
}

void ImageViewWidget::resizeEvent(QResizeEvent *event)
{
    QWidget::resizeEvent(event);
    if (m_hasImage && !m_userAdjusted)
        fitToWindow();
}

void ImageViewWidget::updateScaledPixmap()
{
    if (!m_hasImage || m_sourcePixmap.isNull()) {
        m_scaledPixmap = QPixmap();
        return;
    }

    const int w = qMax(1, static_cast<int>(m_sourcePixmap.width() * m_scale));
    const int h = qMax(1, static_cast<int>(m_sourcePixmap.height() * m_scale));
    m_scaledPixmap = m_sourcePixmap.scaled(w, h, Qt::KeepAspectRatio, Qt::SmoothTransformation);
}

void ImageViewWidget::zoomAt(const QPointF &widgetPos, double factor)
{
    const double oldScale = m_scale;
    const double newScale = qBound(kMinScale, oldScale * factor, kMaxScale);
    if (qFuzzyCompare(oldScale, newScale))
        return;

    const QPointF imagePoint = imagePointAt(widgetPos);
    m_scale = newScale;
    updateScaledPixmap();
    m_offset = widgetPos - imagePoint * m_scale;
    emit scaleChanged(m_scale);
    update();
}

QPointF ImageViewWidget::imagePointAt(const QPointF &widgetPos) const
{
    if (qFuzzyIsNull(m_scale))
        return QPointF();
    return (widgetPos - m_offset) / m_scale;
}
