#include "WindowTitleBar.h"

#include <QHBoxLayout>
#include <QLabel>
#include <QMainWindow>
#include <QMenuBar>
#include <QMouseEvent>
#include <QPushButton>
#include <QSizePolicy>
#include <QToolBar>
#include <QVBoxLayout>
#include <QEvent>

namespace {
constexpr int kWindowControlBtnWidth = 48;
constexpr int kWindowControlBtnHeight = 36;
constexpr int kWindowControlBtnSpacing = 4;
}

WindowTitleBar::WindowTitleBar(QWidget *parent)
    : QFrame(parent)
{
    setObjectName(QStringLiteral("windowTitleBar"));
    setFixedHeight(kWindowControlBtnHeight);
    setupUi();
}

void WindowTitleBar::setupUi()
{
    auto *layout = new QHBoxLayout(this);
    layout->setContentsMargins(12, 0, 8, 0);
    layout->setSpacing(0);

    m_lblTitle = new QLabel(this);
    m_lblTitle->setObjectName(QStringLiteral("windowTitleLabel"));
    m_lblTitle->setSizePolicy(QSizePolicy::Expanding, QSizePolicy::Preferred);
    layout->addWidget(m_lblTitle, 1);

    auto *controls = new QWidget(this);
    controls->setObjectName(QStringLiteral("windowTitleControls"));
    controls->setSizePolicy(QSizePolicy::Fixed, QSizePolicy::Fixed);
    const int controlsWidth = kWindowControlBtnWidth * 3 + kWindowControlBtnSpacing * 2;
    controls->setMinimumWidth(controlsWidth);
    controls->setMaximumWidth(controlsWidth);
    auto *controlsLayout = new QHBoxLayout(controls);
    controlsLayout->setContentsMargins(0, 0, 0, 0);
    controlsLayout->setSpacing(kWindowControlBtnSpacing);

    m_btnMinimize = new QPushButton(QStringLiteral("—"), controls);
    m_btnMinimize->setObjectName(QStringLiteral("windowBtnMinimize"));
    m_btnMinimize->setFixedSize(kWindowControlBtnWidth, kWindowControlBtnHeight);
    m_btnMinimize->setSizePolicy(QSizePolicy::Fixed, QSizePolicy::Fixed);
    m_btnMinimize->setFlat(true);

    m_btnMaximize = new QPushButton(QStringLiteral("□"), controls);
    m_btnMaximize->setObjectName(QStringLiteral("windowBtnMaximize"));
    m_btnMaximize->setFixedSize(kWindowControlBtnWidth, kWindowControlBtnHeight);
    m_btnMaximize->setSizePolicy(QSizePolicy::Fixed, QSizePolicy::Fixed);
    m_btnMaximize->setFlat(true);

    m_btnClose = new QPushButton(QStringLiteral("×"), controls);
    m_btnClose->setObjectName(QStringLiteral("windowBtnClose"));
    m_btnClose->setFixedSize(kWindowControlBtnWidth, kWindowControlBtnHeight);
    m_btnClose->setSizePolicy(QSizePolicy::Fixed, QSizePolicy::Fixed);
    m_btnClose->setFlat(true);

    controlsLayout->addWidget(m_btnMinimize);
    controlsLayout->addWidget(m_btnMaximize);
    controlsLayout->addWidget(m_btnClose);
    layout->addWidget(controls, 0);

    connect(m_btnMinimize, &QPushButton::clicked, this, &WindowTitleBar::minimizeRequested);
    connect(m_btnMaximize, &QPushButton::clicked, this, &WindowTitleBar::maximizeRequested);
    connect(m_btnClose, &QPushButton::clicked, this, &WindowTitleBar::closeRequested);
}

void WindowTitleBar::bindWindow(QWidget *window)
{
    m_window = window;
    if (!m_window)
        return;

    setTitleText(m_window->windowTitle());
    connect(m_window, &QWidget::windowTitleChanged, this, &WindowTitleBar::setTitleText);
    connect(this, &WindowTitleBar::minimizeRequested, m_window, &QWidget::showMinimized);
    connect(this, &WindowTitleBar::maximizeRequested, this, [this]() {
        if (!m_window)
            return;
        if (m_window->isMaximized())
            m_window->showNormal();
        else
            m_window->showMaximized();
        setMaximizedState(m_window->isMaximized());
    });
    connect(this, &WindowTitleBar::closeRequested, m_window, &QWidget::close);
    m_window->installEventFilter(this);
    setMaximizedState(m_window->isMaximized());
}

bool WindowTitleBar::eventFilter(QObject *watched, QEvent *event)
{
    if (watched == m_window && event->type() == QEvent::WindowStateChange) {
        setMaximizedState(m_window->isMaximized());
        return false;
    }
    return QFrame::eventFilter(watched, event);
}

void WindowTitleBar::setTitleText(const QString &title)
{
    if (m_lblTitle)
        m_lblTitle->setText(title);
}

void WindowTitleBar::setMaximizedState(bool maximized)
{
    m_maximized = maximized;
    updateMaximizeButton();
}

void WindowTitleBar::updateMaximizeButton()
{
    if (!m_btnMaximize)
        return;
    m_btnMaximize->setText(m_maximized ? QStringLiteral("❐") : QStringLiteral("□"));
    m_btnMaximize->setToolTip(m_maximized ? QStringLiteral("还原") : QStringLiteral("最大化"));
}

void WindowTitleBar::mousePressEvent(QMouseEvent *event)
{
    if (event->button() == Qt::LeftButton && m_window) {
        m_dragging = true;
        m_dragStartPos = event->globalPos();
        m_windowStartPos = m_window->frameGeometry().topLeft();
        event->accept();
        return;
    }
    QFrame::mousePressEvent(event);
}

void WindowTitleBar::mouseMoveEvent(QMouseEvent *event)
{
    if (m_dragging && m_window) {
        if (m_maximized) {
            m_window->showNormal();
            setMaximizedState(false);
            m_dragStartPos = event->globalPos();
            m_windowStartPos = m_window->frameGeometry().topLeft();
        }
        const QPoint delta = event->globalPos() - m_dragStartPos;
        m_window->move(m_windowStartPos + delta);
        event->accept();
        return;
    }
    QFrame::mouseMoveEvent(event);
}

void WindowTitleBar::mouseReleaseEvent(QMouseEvent *event)
{
    if (event->button() == Qt::LeftButton)
        m_dragging = false;
    QFrame::mouseReleaseEvent(event);
}

void WindowTitleBar::mouseDoubleClickEvent(QMouseEvent *event)
{
    if (event->button() == Qt::LeftButton) {
        emit maximizeRequested();
        event->accept();
        return;
    }
    QFrame::mouseDoubleClickEvent(event);
}

void installCustomTitleBar(QMainWindow *window)
{
    if (!window)
        return;

    window->setWindowFlag(Qt::FramelessWindowHint, true);

    auto *titleBar = new WindowTitleBar(window);
    titleBar->bindWindow(window);

    auto *topHost = new QWidget(window);
    auto *topLayout = new QVBoxLayout(topHost);
    topLayout->setContentsMargins(0, 0, 0, 0);
    topLayout->setSpacing(0);
    topLayout->addWidget(titleBar);

    if (QMenuBar *menuBar = window->menuBar()) {
        menuBar->setParent(topHost);
        menuBar->setObjectName(QStringLiteral("mainMenuBar"));
        topLayout->addWidget(menuBar);
    }

    const QList<QToolBar *> toolbars = window->findChildren<QToolBar *>();
    for (QToolBar *toolbar : toolbars) {
        toolbar->setParent(topHost);
        topLayout->addWidget(toolbar);
    }

    window->setMenuWidget(topHost);
}
