QT       += core gui network

greaterThan(QT_MAJOR_VERSION, 4): QT += widgets

# Qt SerialPort: prefer system qmake module, else local dev headers (see .deps/)
SERIALPORT_DEV = $$PWD/.deps/qt5serialport-dev/usr
exists($$SERIALPORT_DEV/include/x86_64-linux-gnu/qt5/QtSerialPort/qserialport.h) {
    INCLUDEPATH += $$SERIALPORT_DEV/include/x86_64-linux-gnu/qt5
    LIBS += /usr/lib/x86_64-linux-gnu/libQt5SerialPort.so.5
    DEFINES += QT_SERIALPORT_LIB
} else {
    QT += serialport
}

CONFIG += c++11

TARGET = AVisionPro
TEMPLATE = app

DEFINES += QT_DEPRECATED_WARNINGS

INCLUDEPATH += \
    Auth \
    Settings \
    Dialogs \
    Widgets \
    PlcClient \
    SerialClient \
    FlowEditor \
    ../AVision/snap7

SOURCES += \
    Auth/AuthManager.cpp \
    Settings/AppSettings.cpp \
    Settings/AppSettingsSignals.cpp \
    Settings/FlowStore.cpp \
    Dialogs/LoginDialog.cpp \
    Dialogs/ChangePasswordDialog.cpp \
    Dialogs/PlcSettingsDialog.cpp \
    Dialogs/SerialSettingsDialog.cpp \
    Dialogs/SerialPortEditDialog.cpp \
    Dialogs/PlcVariableEditDialog.cpp \
    Dialogs/PlcFlowTriggerDialog.cpp \
    Dialogs/PlcFlowTriggerEditDialog.cpp \
    Dialogs/VisionServerEditDialog.cpp \
    Dialogs/VisionServerSettingsDialog.cpp \
    Dialogs/SystemSettingsDialog.cpp \
    Dialogs/GlobalVariableEditDialog.cpp \
    Dialogs/GlobalVariablesDialog.cpp \
    PlcClient/PlcClient.cpp \
    PlcClient/PlcFlowTriggerMonitor.cpp \
    SerialClient/SerialClient.cpp \
    SerialClient/SerialHelper.cpp \
    SerialClient/AngleConverter.cpp \
    SerialClient/SerialClientManager.cpp \
    FlowEditor/FlowNodeItem.cpp \
    FlowEditor/FlowConnectionItem.cpp \
    FlowEditor/FlowScene.cpp \
    FlowEditor/FlowCanvasView.cpp \
    FlowEditor/FlowEditorWindow.cpp \
    FlowEditor/FlowNodePaletteWidget.cpp \
    FlowEditor/FlowNodeInfoPanel.cpp \
    FlowEditor/FlowNodeSettingsDialog.cpp \
    FlowEditor/FlowRunner.cpp \
    FlowEditor/FlowRunnerManager.cpp \
    FlowEditor/FlowNodePortMap.cpp \
    FlowEditor/FlowNodeInputBinding.cpp \
    FlowEditor/FlowInputBindingsPanel.cpp \
    Widgets/ImageViewWidget.cpp \
    Widgets/WindowTitleBar.cpp \
    VisionClient/VisionClient.cpp \
    VisionClient/VisionClientManager.cpp \
    VisionClient/VisionVariableFetcher.cpp \
    VisionClient/ImagePathHelper.cpp \
    main.cpp \
    mainwindow.cpp

HEADERS += \
    Auth/UserRole.h \
    Auth/AuthManager.h \
    Settings/VisionServerEntry.h \
    Settings/PlcVariableEntry.h \
    Settings/PlcFlowTriggerEntry.h \
    Settings/FlowStore.h \
    Settings/AppSettings.h \
    Settings/AppSettingsSignals.h \
    Settings/SerialPortEntry.h \
    Settings/GlobalVariableEntry.h \
    Dialogs/LoginDialog.h \
    Dialogs/ChangePasswordDialog.h \
    Dialogs/PlcSettingsDialog.h \
    Dialogs/SerialSettingsDialog.h \
    Dialogs/SerialPortEditDialog.h \
    Dialogs/PlcVariableEditDialog.h \
    Dialogs/PlcFlowTriggerDialog.h \
    Dialogs/PlcFlowTriggerEditDialog.h \
    Dialogs/VisionServerEditDialog.h \
    Dialogs/VisionServerSettingsDialog.h \
    Dialogs/SystemSettingsDialog.h \
    Dialogs/GlobalVariableEditDialog.h \
    Dialogs/GlobalVariablesDialog.h \
    PlcClient/PlcClient.h \
    PlcClient/PlcFlowTriggerMonitor.h \
    SerialClient/SerialClient.h \
    SerialClient/SerialHelper.h \
    SerialClient/AngleConverter.h \
    SerialClient/SerialClientManager.h \
    FlowEditor/FlowNodeTypes.h \
    FlowEditor/FlowNodeItem.h \
    FlowEditor/FlowConnectionItem.h \
    FlowEditor/FlowScene.h \
    FlowEditor/FlowCanvasView.h \
    FlowEditor/FlowEditorWindow.h \
    FlowEditor/FlowNodePaletteWidget.h \
    FlowEditor/FlowNodeInfoPanel.h \
    FlowEditor/FlowNodeConfigDefaults.h \
    FlowEditor/FlowNodeSettingsDialog.h \
    FlowEditor/FlowRunner.h \
    FlowEditor/FlowRunnerManager.h \
    FlowEditor/FlowNodePortMap.h \
    FlowEditor/FlowNodeInputBinding.h \
    FlowEditor/FlowInputBindingsPanel.h \
    Widgets/ImageViewWidget.h \
    Widgets/WindowTitleBar.h \
    VisionClient/VisionClient.h \
    VisionClient/VisionClientManager.h \
    VisionClient/VisionVariableFetcher.h \
    VisionClient/ImagePathHelper.h \
    mainwindow.h

FORMS += mainwindow.ui

LIBS += -L$$PWD/../AVision/snap7 -lsnap7

qnx: target.path = /tmp/$${TARGET}/bin
else: unix:!android: target.path = /opt/$${TARGET}/bin
!isEmpty(target.path): INSTALLS += target
