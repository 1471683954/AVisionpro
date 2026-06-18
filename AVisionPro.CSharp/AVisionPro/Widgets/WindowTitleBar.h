#ifndef WINDOWTITLEBAR_H
#define WINDOWTITLEBAR_H

#include <QFrame>
#include <QPoint>

class QLabel;
class QPushButton;
class QMainWindow;

class WindowTitleBar : public QFrame
{
    Q_OBJECT

public:
    explicit WindowTitleBar(QWidget *parent = nullptr);

    void bindWindow(QWidget *window);
    void setTitleText(const QString &title);
    void setMaximizedState(bool maximized);

signals:
    void minimizeRequested();
    void maximizeRequested();
    void closeRequested();

protected:
    bool eventFilter(QObject *watched, QEvent *event) override;
    void mousePressEvent(QMouseEvent *event) override;
    void mouseMoveEvent(QMouseEvent *event) override;
    void mouseReleaseEvent(QMouseEvent *event) override;
    void mouseDoubleClickEvent(QMouseEvent *event) override;

private:
    void setupUi();
    void updateMaximizeButton();

    QWidget *m_window = nullptr;
    QLabel *m_lblTitle = nullptr;
    QPushButton *m_btnMinimize = nullptr;
    QPushButton *m_btnMaximize = nullptr;
    QPushButton *m_btnClose = nullptr;
    bool m_dragging = false;
    bool m_maximized = false;
    QPoint m_dragStartPos;
    QPoint m_windowStartPos;
};

void installCustomTitleBar(QMainWindow *window);

#endif // WINDOWTITLEBAR_H
