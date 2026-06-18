#ifndef MAINWINDOW_H
#define MAINWINDOW_H

#include <QMainWindow>
#include <QVector>
#include <QJsonObject>
#include "Settings/AppSettings.h"
#include "Auth/UserRole.h"

class QMenu;
class QAction;
class QLabel;
class ImageViewWidget;
class AuthManager;
class FlowEditorWindow;

namespace Ui {
class MainWindow;
}

class MainWindow : public QMainWindow
{
    Q_OBJECT

public:
    explicit MainWindow(QWidget *parent = nullptr);
    ~MainWindow();

private slots:
    void onClearLogClicked();
    void onClientResponse(const QJsonObject &response);
    void onLoginTriggered();
    void onLogoutTriggered();
    void onChangePasswordTriggered();
    void onPlcSettingsTriggered();
    void onSerialSettingsTriggered();
    void onVisionServerSettingsTriggered();
    void onSystemSettingsTriggered();
    void onGlobalVariablesTriggered();
    void onFlowSettingsTriggered();
    void onAuthStateChanged(bool loggedIn);
    void onUserChanged(const QString &username, UserRole role);

private:
    void setupMenus();
    void setupStatusBar();
    void updateAuthUi();
    void updatePermissionUi();
    void rebuildImageGrid(int rows, int cols);
    ImageViewWidget *primaryImageView() const;
    void updateVisionStatusSummary(int connectedCount, int totalCount);
    void updateSerialStatusSummary(int connectedCount, int totalCount);

    void logMessage(const QString &message, const QString &type = QStringLiteral("INFO"));
    void connectPlc();
    void disconnectPlc();
    void connectSerial();
    void setVisionStatusLabel(const QString &text, const QString &status);
    void setPlcStatusLabel(const QString &text, const QString &status);
    void setSerialStatusLabel(const QString &text, const QString &status);
    void displayImageAt(int windowIndex, const QByteArray &imageData, const QString &varName,
                        bool showResult = false, bool isOk = false);

    Ui::MainWindow *ui;
    AuthManager *m_auth;
    QWidget *m_imageGridHost;
    QVector<ImageViewWidget *> m_imageViews;
    QPixmap m_lastPixmap;
    bool m_hasLastPixmap;

    QMenu *m_menuUser;
    QMenu *m_menuSettings;
    QMenu *m_menuVariables;
    QAction *m_actionLogin;
    QAction *m_actionLogout;
    QAction *m_actionChangePassword;
    QAction *m_actionPlcSettings;
    QAction *m_actionSerialSettings;
    QAction *m_actionVisionServerSettings;
    QAction *m_actionSystemSettings;
    QAction *m_actionFlowSettings;
    QAction *m_actionGlobalVariables;
    QLabel *m_lblUserInfo;
    QLabel *m_lblRoleInfo;
    QLabel *m_lblVisionStatus;
    QLabel *m_lblPlcStatus;
    QLabel *m_lblSerialStatus;
    FlowEditorWindow *m_flowEditorWindow;
};

#endif // MAINWINDOW_H
