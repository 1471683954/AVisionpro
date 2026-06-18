#include "mainwindow.h"
#include "VisionClient/VisionClientManager.h"
#include <QApplication>

static const char *kIndustrialStyle = R"(
QMainWindow, QWidget {
    background-color: #2b3a4a;
    color: #e8edf2;
    font-family: "Microsoft YaHei", "WenQuanYi Micro Hei", sans-serif;
    font-size: 13px;
}
QFrame#windowTitleBar {
    background-color: #141c26;
    border-bottom: 1px solid #2a3848;
}
QLabel#windowTitleLabel {
    color: #dce4ec;
    font-size: 13px;
    font-weight: bold;
}
QPushButton#windowBtnMinimize, QPushButton#windowBtnMaximize, QPushButton#windowBtnClose {
    background-color: transparent;
    border: none;
    border-radius: 0;
    color: #c8d4e0;
    min-width: 48px;
    max-width: 48px;
    min-height: 36px;
    max-height: 36px;
    padding: 0;
    margin: 0;
}
QPushButton#windowBtnMinimize, QPushButton#windowBtnMaximize {
    font-size: 14px;
}
QPushButton#windowBtnMinimize:hover, QPushButton#windowBtnMaximize:hover {
    background-color: #243040;
    color: #ffffff;
}
QPushButton#windowBtnClose {
    font-size: 17px;
}
QPushButton#windowBtnClose:hover {
    background-color: #c42b1c;
    color: #ffffff;
}
QMenuBar, QMenuBar#mainMenuBar {
    background-color: #1a2430;
    color: #dce4ec;
    border: none;
    border-bottom: 1px solid #2a3848;
    padding: 2px 6px;
}
QMenuBar::item {
    background: transparent;
    padding: 5px 12px;
    border-radius: 3px;
}
QMenuBar::item:selected {
    background-color: #2a5080;
}
QMenu {
    background-color: #1e2a36;
    color: #e8edf2;
    border: 1px solid #3a4858;
    padding: 4px 0;
}
QMenu::item {
    padding: 6px 28px 6px 20px;
}
QMenu::item:selected {
    background-color: #2a5080;
}
QGroupBox {
    border: 1px solid #4a5f73;
    border-radius: 4px;
    margin-top: 10px;
    padding-top: 14px;
    font-weight: bold;
    color: #b8c9d9;
}
QGroupBox::title {
    subcontrol-origin: margin;
    left: 10px;
    padding: 0 6px;
}
QLineEdit, QSpinBox {
    background-color: #1e2a36;
    border: 1px solid #4a5f73;
    border-radius: 3px;
    padding: 4px 8px;
    color: #e8edf2;
    selection-background-color: #3d7ab8;
}
QLineEdit:disabled {
    background-color: #253240;
    color: #7a8a9a;
}
QPushButton {
    background-color: #3d5a73;
    border: 1px solid #5a7a94;
    border-radius: 3px;
    padding: 6px 16px;
    color: #e8edf2;
    min-width: 72px;
}
QPushButton:hover {
    background-color: #4a6d8a;
}
QPushButton:pressed {
    background-color: #2d4a63;
}
QPushButton:disabled {
    background-color: #2a3540;
    color: #6a7a8a;
    border-color: #3a4a5a;
}
QCheckBox {
    spacing: 6px;
    color: #c8d8e8;
}
QCheckBox::indicator {
    width: 16px;
    height: 16px;
    border: 1px solid #5a7a94;
    border-radius: 2px;
    background-color: #1e2a36;
}
QCheckBox::indicator:checked {
    background-color: #3d8abf;
    border-color: #5aa0d0;
}
QLabel#lblVisionStatus, QLabel#lblPlcStatus, QLabel#lblSerialStatus {
    font-weight: bold;
    padding: 2px 8px;
    border-radius: 3px;
}
QLabel#lblVisionStatus[status="connected"], QLabel#lblPlcStatus[status="connected"],
QLabel#lblSerialStatus[status="connected"] {
    color: #5dd39e;
}
QLabel#lblVisionStatus[status="disconnected"], QLabel#lblPlcStatus[status="disconnected"],
QLabel#lblSerialStatus[status="disconnected"] {
    color: #e07070;
}
QLabel#lblVisionStatus[status="connecting"], QLabel#lblPlcStatus[status="connecting"],
QLabel#lblSerialStatus[status="connecting"] {
    color: #f0c060;
}
QWidget#imageGridHost {
    background-color: #1a2430;
}
QFrame#imageGridSepV, QFrame#imageGridSepH, QFrame#imageGridSepCorner {
    background-color: #6a849c;
    border: none;
}
QWidget#imageView, QWidget[objectName^="imageView_"] {
    background-color: #141c26;
    border: 1px solid #3a4858;
}
QTextEdit {
    background-color: #1a2430;
    border: 1px solid #4a5f73;
    border-radius: 3px;
    color: #c8d8e8;
    font-family: "Consolas", "Courier New", monospace;
    font-size: 12px;
}
QTableWidget {
    background-color: #1e2a36;
    alternate-background-color: #243040;
    border: 1px solid #4a5f73;
    border-radius: 3px;
    color: #e8edf2;
    gridline-color: #3a4a5a;
    selection-background-color: #2a5080;
    selection-color: #ffffff;
}
QTableWidget::item {
    padding: 4px 6px;
}
QHeaderView::section {
    background-color: #253240;
    color: #b8c9d9;
    border: 1px solid #4a5f73;
    padding: 6px 8px;
    font-weight: bold;
}
QSpinBox::up-button, QSpinBox::down-button {
    background-color: #3d5a73;
    border: 1px solid #5a7a94;
}
QFrame#flowToolPanel {
    background-color: #171f28;
    border: none;
    border-right: 1px solid #2a3848;
}
QFrame#flowInfoPanel {
    background-color: #171f28;
    border: none;
    border-left: 1px solid #2a3848;
}
QScrollArea#flowInfoScroll {
    background-color: transparent;
    border: none;
}
QLabel#flowInfoEmpty {
    color: #6a7888;
    font-size: 12px;
    line-height: 1.4;
}
QLabel#flowInfoTitle {
    color: #e8edf2;
    font-size: 15px;
    font-weight: bold;
}
QLabel#flowInfoType {
    color: #8a9aaa;
    font-size: 11px;
}
QLabel#flowInfoDesc {
    color: #6a7888;
    font-size: 11px;
    padding-bottom: 4px;
}
QLabel#flowInfoStatus {
    color: #b8c4d0;
    font-size: 12px;
    background-color: #222c38;
    border: 1px solid #3a4858;
    border-radius: 4px;
    padding: 6px 8px;
}
QLabel#flowInfoSectionTitle {
    color: #8a9aaa;
    font-size: 11px;
    font-weight: bold;
    margin-top: 2px;
}
QLabel#flowInfoSectionBody {
    color: #c8d4e0;
    font-size: 12px;
    line-height: 1.45;
    padding-left: 2px;
}
QFrame#flowCanvasFrame {
    background-color: #141c26;
    border: none;
}
QFrame#flowCanvasToolbar {
    background-color: #1a222c;
    border-bottom: 1px solid #2a3848;
}
QLabel#flowSectionTitle, QLabel#flowPaletteTitle {
    color: #8a9aaa;
    font-size: 11px;
    font-weight: bold;
}
QLabel#flowCanvasHint, QLabel#flowPaletteHint {
    color: #6a7888;
    font-size: 11px;
}
QLabel#flowZoomLabel {
    color: #b8c4d0;
    font-size: 12px;
    background-color: #222c38;
    border: 1px solid #3a4858;
    border-radius: 3px;
    padding: 2px 6px;
}
QLineEdit#flowPaletteSearch {
    background-color: #222c38;
    border: 1px solid #3a4858;
    border-radius: 4px;
    padding: 5px 8px;
    color: #e8edf2;
}
QTreeWidget#flowPaletteTree {
    background-color: #171f28;
    border: 1px solid #2a3848;
    border-radius: 4px;
    color: #dce4ec;
    outline: none;
}
QTreeWidget#flowPaletteTree::item {
    padding: 4px 2px;
    border-radius: 3px;
}
QTreeWidget#flowPaletteTree::item:hover {
    background-color: #243040;
}
QTreeWidget#flowPaletteTree::item:selected {
    background-color: #2a5080;
    color: #ffffff;
}
QListWidget#flowListWidget {
    background-color: #222c38;
    border: 1px solid #3a4858;
    border-radius: 4px;
    color: #e8edf2;
    min-height: 72px;
    max-height: 96px;
}
QToolBar#flowMainToolbar {
    background-color: #1e2a36;
    border-bottom: 1px solid #3a4858;
    spacing: 6px;
    padding: 4px 8px;
}
QPushButton#btnFlowRun {
    background-color: #1e6b45;
    border: 1px solid #2a9d6e;
    border-radius: 4px;
    color: #ffffff;
    font-weight: bold;
    padding: 6px 16px;
    min-width: 80px;
}
QPushButton#btnFlowRun:hover {
    background-color: #25855a;
}
QPushButton#btnFlowRun:disabled {
    background-color: #2a3038;
    border-color: #4a5560;
    color: #6a7580;
}
QPushButton#btnFlowSave {
    background-color: #2d6a9f;
    border: 1px solid #3d8abf;
    border-radius: 4px;
    padding: 6px 14px;
}
QPushButton#btnFlowSave:hover {
    background-color: #3d8abf;
}
QGraphicsView#flowCanvasView {
    background-color: #141c26;
    border: none;
}
)";

int main(int argc, char *argv[])
{
    QApplication app(argc, argv);
    qRegisterMetaType<VisionConnectResult>("VisionConnectResult");
    qRegisterMetaType<VisionSyncResult>("VisionSyncResult");
    qRegisterMetaType<QJsonObject>("QJsonObject");
    app.setApplicationName(QStringLiteral("AVisionPro"));
    app.setOrganizationName(QStringLiteral("AVisionPro"));
    app.setStyleSheet(QString::fromUtf8(kIndustrialStyle));

    MainWindow w;
    w.show();

    return app.exec();
}
