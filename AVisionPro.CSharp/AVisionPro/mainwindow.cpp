#include "mainwindow.h"
#include "ui_mainwindow.h"

#include "Auth/AuthManager.h"
#include "Auth/UserRole.h"
#include "Dialogs/ChangePasswordDialog.h"
#include "Dialogs/LoginDialog.h"
#include "Dialogs/PlcSettingsDialog.h"
#include "Dialogs/SerialSettingsDialog.h"
#include "Dialogs/VisionServerSettingsDialog.h"
#include "Dialogs/SystemSettingsDialog.h"
#include "Dialogs/GlobalVariablesDialog.h"
#include "FlowEditor/FlowEditorWindow.h"
#include "FlowEditor/FlowRunnerManager.h"
#include "PlcClient/PlcClient.h"
#include "PlcClient/PlcFlowTriggerMonitor.h"
#include "SerialClient/SerialClientManager.h"
#include "Settings/VisionServerEntry.h"
#include "Settings/AppSettings.h"
#include "VisionClient/VisionClientManager.h"
#include "VisionClient/VisionClient.h"
#include "Widgets/ImageViewWidget.h"
#include "Widgets/WindowTitleBar.h"

#include <QDateTime>
#include <QFrame>
#include <QGridLayout>
#include <QHBoxLayout>
#include <QLabel>
#include <QMenuBar>
#include <QMessageBox>
#include <QPixmap>
#include <QStatusBar>
#include <QStyle>
#include <QTextCursor>
#include <QVBoxLayout>

MainWindow::MainWindow(QWidget *parent)
    : QMainWindow(parent)
    , ui(new Ui::MainWindow)
    , m_auth(AuthManager::instance())
    , m_imageGridHost(nullptr)
    , m_hasLastPixmap(false)
    , m_flowEditorWindow(nullptr)
{
    ui->setupUi(this);

    ui->verticalLayout_main->setStretchFactor(ui->groupImage, 1);
    ui->verticalLayout_main->setStretchFactor(ui->groupLog, 0);

    setupMenus();
    setupStatusBar();

    connect(ui->btnClearLog, &QPushButton::clicked, this, &MainWindow::onClearLogClicked);

    VisionClientManager *visionManager = VisionClientManager::instance();
    connect(visionManager, &VisionClientManager::clientResponseReceived, this,
            [this](VisionClient *, const QJsonObject &response) {
                onClientResponse(response);
            });
    connect(visionManager, &VisionClientManager::connectionsSummaryChanged, this,
            &MainWindow::updateVisionStatusSummary);
    connect(visionManager, &VisionClientManager::serverConnectionChanged, this,
            [this](const QString &serverId, bool connected) {
                const VisionServerEntry server = AppSettings::instance()->serverById(serverId);
                if (server.id.isEmpty())
                    return;
                if (connected) {
                    logMessage(QStringLiteral("视觉服务器已连接: %1").arg(server.displayText()),
                               QStringLiteral("SUCCESS"));
                } else {
                    logMessage(QStringLiteral("视觉服务器已断开: %1").arg(server.displayText()),
                               QStringLiteral("WARNING"));
                }
            });

    connect(m_auth, &AuthManager::loginStateChanged, this, &MainWindow::onAuthStateChanged);
    connect(m_auth, &AuthManager::userChanged, this, &MainWindow::onUserChanged);

    connect(PlcClient::instance(), &PlcClient::connectionChanged, this, [this](bool connected) {
        if (connected) {
            setPlcStatusLabel(QStringLiteral("已连接 %1").arg(PlcClient::instance()->connectedIp()),
                              QStringLiteral("connected"));
        } else {
            setPlcStatusLabel(QStringLiteral("未连接"), QStringLiteral("disconnected"));
        }
    });

    SerialClientManager *serialManager = SerialClientManager::instance();
    connect(serialManager, &SerialClientManager::connectionsSummaryChanged, this,
            &MainWindow::updateSerialStatusSummary);
    connect(serialManager, &SerialClientManager::portConnectionChanged, this,
            [this](const QString &portId, bool connected) {
                const SerialPortEntry entry = AppSettings::instance()->serialPortById(portId);
                if (entry.id.isEmpty())
                    return;
                if (connected) {
                    logMessage(QStringLiteral("串口已连接: %1").arg(entry.displayText()),
                               QStringLiteral("SUCCESS"));
                } else {
                    logMessage(QStringLiteral("串口已断开: %1").arg(entry.displayText()),
                               QStringLiteral("WARNING"));
                }
            });

    connect(PlcFlowTriggerMonitor::instance(), &PlcFlowTriggerMonitor::flowTriggered,
            this, [this](const QString &flowId, const QString &flowName,
                         const QString &variableName, const QString &fromValue, const QString &toValue) {
        logMessage(QStringLiteral("PLC 触发流程「%1」：变量 %2 由 %3 变为 %4")
                       .arg(flowName, variableName, fromValue, toValue),
                   QStringLiteral("SUCCESS"));
        FlowRunnerManager::instance()->runFlow(flowId, flowName);
    });

    connect(FlowRunnerManager::instance(), &FlowRunnerManager::logMessage, this, &MainWindow::logMessage);
    connect(FlowRunnerManager::instance(), &FlowRunnerManager::displayImageAt, this, &MainWindow::displayImageAt);

    setVisionStatusLabel(QStringLiteral("0/0 已连接"), QStringLiteral("disconnected"));
    setPlcStatusLabel(QStringLiteral("未连接"), QStringLiteral("disconnected"));
    setSerialStatusLabel(QStringLiteral("0/0 已连接"), QStringLiteral("disconnected"));
    rebuildImageGrid(AppSettings::instance()->layoutRows(), AppSettings::instance()->layoutCols());

    m_auth->login(QStringLiteral("admin"), QStringLiteral("123456"));
    updateAuthUi();
    updatePermissionUi();

    logMessage(QStringLiteral("AVisionPro 视觉监控客户端已启动"), QStringLiteral("INFO"));
    logMessage(QStringLiteral("已以管理员身份登录（admin）"), QStringLiteral("INFO"));
    logMessage(QStringLiteral("视觉/PLC/串口连接请在对应设置中开启"), QStringLiteral("INFO"));

    const AppSettings *appSettings = AppSettings::instance();
    visionManager->connectEnabledServers();
    updateVisionStatusSummary(visionManager->connectedCount(), visionManager->serverCount());
    if (appSettings->plcConnectionEnabled())
        connectPlc();
    serialManager->connectEnabledPorts();
    updateSerialStatusSummary(serialManager->connectedCount(), serialManager->portCount());

    installCustomTitleBar(this);
}

MainWindow::~MainWindow()
{
    delete ui;
}

void MainWindow::setupMenus()
{
    auto *menuBar = new QMenuBar(this);
    setMenuBar(menuBar);

    m_menuUser = menuBar->addMenu(QStringLiteral("用户(&U)"));
    m_actionLogin = m_menuUser->addAction(QStringLiteral("登录..."));
    m_actionLogout = m_menuUser->addAction(QStringLiteral("注销"));
    m_menuUser->addSeparator();
    m_actionChangePassword = m_menuUser->addAction(QStringLiteral("修改密码..."));

    m_menuSettings = menuBar->addMenu(QStringLiteral("设置(&S)"));
    m_actionVisionServerSettings = m_menuSettings->addAction(QStringLiteral("视觉服务器..."));
    m_actionPlcSettings = m_menuSettings->addAction(QStringLiteral("PLC 通信设置..."));
    m_actionSerialSettings = m_menuSettings->addAction(QStringLiteral("串口通信设置..."));
    m_actionFlowSettings = m_menuSettings->addAction(QStringLiteral("流程设置..."));
    m_actionSystemSettings = m_menuSettings->addAction(QStringLiteral("系统设置..."));

    m_menuVariables = menuBar->addMenu(QStringLiteral("变量(&V)"));
    m_actionGlobalVariables = m_menuVariables->addAction(QStringLiteral("全局变量管理..."));

    connect(m_actionLogin, &QAction::triggered, this, &MainWindow::onLoginTriggered);
    connect(m_actionLogout, &QAction::triggered, this, &MainWindow::onLogoutTriggered);
    connect(m_actionChangePassword, &QAction::triggered, this, &MainWindow::onChangePasswordTriggered);
    connect(m_actionVisionServerSettings, &QAction::triggered, this, &MainWindow::onVisionServerSettingsTriggered);
    connect(m_actionPlcSettings, &QAction::triggered, this, &MainWindow::onPlcSettingsTriggered);
    connect(m_actionSerialSettings, &QAction::triggered, this, &MainWindow::onSerialSettingsTriggered);
    connect(m_actionFlowSettings, &QAction::triggered, this, &MainWindow::onFlowSettingsTriggered);
    connect(m_actionSystemSettings, &QAction::triggered, this, &MainWindow::onSystemSettingsTriggered);
    connect(m_actionGlobalVariables, &QAction::triggered, this, &MainWindow::onGlobalVariablesTriggered);
}

void MainWindow::setupStatusBar()
{
    m_lblVisionStatus = new QLabel(QStringLiteral("视觉: 未连接"), this);
    m_lblVisionStatus->setObjectName(QStringLiteral("lblVisionStatus"));
    m_lblPlcStatus = new QLabel(QStringLiteral("PLC: 未连接"), this);
    m_lblPlcStatus->setObjectName(QStringLiteral("lblPlcStatus"));
    m_lblSerialStatus = new QLabel(QStringLiteral("串口: 未连接"), this);
    m_lblSerialStatus->setObjectName(QStringLiteral("lblSerialStatus"));
    m_lblUserInfo = new QLabel(QStringLiteral("用户: 未登录"), this);
    m_lblRoleInfo = new QLabel(QStringLiteral("权限: -"), this);
    m_lblUserInfo->setObjectName(QStringLiteral("lblUserInfo"));
    m_lblRoleInfo->setObjectName(QStringLiteral("lblRoleInfo"));

    statusBar()->addPermanentWidget(m_lblVisionStatus);
    statusBar()->addPermanentWidget(m_lblPlcStatus);
    statusBar()->addPermanentWidget(m_lblSerialStatus);
    statusBar()->addPermanentWidget(m_lblUserInfo);
    statusBar()->addPermanentWidget(m_lblRoleInfo);
    statusBar()->showMessage(QStringLiteral("就绪"));
}

void MainWindow::updateAuthUi()
{
    const bool loggedIn = m_auth->isLoggedIn();
    m_actionLogin->setVisible(!loggedIn);
    m_actionLogout->setVisible(loggedIn);
    m_actionChangePassword->setEnabled(loggedIn);

    if (loggedIn) {
        m_lblUserInfo->setText(QStringLiteral("用户: %1").arg(m_auth->currentUsername()));
        m_lblRoleInfo->setText(QStringLiteral("权限: %1").arg(userRoleDisplayName(m_auth->currentRole())));
    } else {
        m_lblUserInfo->setText(QStringLiteral("用户: 未登录"));
        m_lblRoleInfo->setText(QStringLiteral("权限: -"));
    }
}

void MainWindow::updatePermissionUi()
{
    const bool loggedIn = m_auth->isLoggedIn();
    const bool canOperate = loggedIn;
    const bool canPlc = m_auth->canAccessPlcSettings();
    const bool canSystem = m_auth->canAccessSystemSettings();

    ui->btnClearLog->setEnabled(canOperate);

    m_actionVisionServerSettings->setEnabled(canPlc);
    m_actionPlcSettings->setEnabled(canPlc);
    m_actionSerialSettings->setEnabled(canPlc);
    m_actionFlowSettings->setEnabled(canPlc);
    m_actionSystemSettings->setEnabled(canSystem);
    m_actionGlobalVariables->setEnabled(canPlc);
}

void MainWindow::rebuildImageGrid(int rows, int cols)
{
    if (!isValidLayoutGrid(rows, cols)) {
        rows = 1;
        cols = 1;
    }

    if (m_imageGridHost) {
        ui->verticalLayout_image->removeWidget(m_imageGridHost);
        m_imageGridHost->deleteLater();
        m_imageGridHost = nullptr;
    }
    m_imageViews.clear();

    m_imageGridHost = new QWidget(ui->groupImage);
    m_imageGridHost->setObjectName(QStringLiteral("imageGridHost"));
    m_imageGridHost->setSizePolicy(QSizePolicy::Expanding, QSizePolicy::Expanding);
    auto *grid = new QGridLayout(m_imageGridHost);
    grid->setContentsMargins(0, 0, 0, 0);
    grid->setSpacing(0);

    auto makeVerticalSep = [this]() {
        auto *line = new QFrame(m_imageGridHost);
        line->setObjectName(QStringLiteral("imageGridSepV"));
        line->setFrameShape(QFrame::VLine);
        line->setFrameShadow(QFrame::Plain);
        line->setLineWidth(2);
        line->setFixedWidth(3);
        return line;
    };
    auto makeHorizontalSep = [this]() {
        auto *line = new QFrame(m_imageGridHost);
        line->setObjectName(QStringLiteral("imageGridSepH"));
        line->setFrameShape(QFrame::HLine);
        line->setFrameShadow(QFrame::Plain);
        line->setLineWidth(2);
        line->setFixedHeight(3);
        return line;
    };

    for (int r = 0; r < rows; ++r) {
        for (int c = 0; c < cols; ++c) {
            auto *view = new ImageViewWidget(m_imageGridHost);
            const int index = r * cols + c;
            view->setObjectName(QStringLiteral("imageView_%1").arg(index));
            grid->addWidget(view, r * 2, c * 2);
            m_imageViews.append(view);
        }
    }

    for (int r = 0; r < rows; ++r) {
        grid->setRowStretch(r * 2, 1);
        for (int c = 0; c < cols - 1; ++c)
            grid->addWidget(makeVerticalSep(), r * 2, c * 2 + 1);
    }
    for (int c = 0; c < cols; ++c) {
        grid->setColumnStretch(c * 2, 1);
        for (int r = 0; r < rows - 1; ++r)
            grid->addWidget(makeHorizontalSep(), r * 2 + 1, c * 2);
    }
    for (int r = 0; r < rows - 1; ++r) {
        for (int c = 0; c < cols - 1; ++c) {
            auto *corner = new QFrame(m_imageGridHost);
            corner->setObjectName(QStringLiteral("imageGridSepCorner"));
            corner->setFixedSize(3, 3);
            grid->addWidget(corner, r * 2 + 1, c * 2 + 1);
        }
    }

    ui->verticalLayout_image->addWidget(m_imageGridHost, 1);

    if (m_hasLastPixmap && primaryImageView())
        primaryImageView()->setImage(m_lastPixmap, true);
}

ImageViewWidget *MainWindow::primaryImageView() const
{
    return m_imageViews.isEmpty() ? nullptr : m_imageViews.first();
}

void MainWindow::onLoginTriggered()
{
    LoginDialog dialog(this);
    if (dialog.exec() != QDialog::Accepted)
        return;

    QString errorMessage;
    if (!m_auth->login(dialog.username(), dialog.password(), &errorMessage)) {
        QMessageBox::warning(this, QStringLiteral("登录失败"), errorMessage);
        return;
    }

    logMessage(QStringLiteral("用户 %1 已登录，权限: %2")
                   .arg(m_auth->currentUsername(), userRoleDisplayName(m_auth->currentRole())),
               QStringLiteral("SUCCESS"));
    updateAuthUi();
    updatePermissionUi();
    statusBar()->showMessage(QStringLiteral("登录成功"), 3000);
}

void MainWindow::onLogoutTriggered()
{
    const QString username = m_auth->currentUsername();
    VisionClientManager::instance()->disconnectAll();
    m_auth->logout();
    logMessage(QStringLiteral("用户 %1 已注销").arg(username), QStringLiteral("INFO"));
    updateAuthUi();
    updatePermissionUi();
    statusBar()->showMessage(QStringLiteral("已注销"), 3000);
}

void MainWindow::onChangePasswordTriggered()
{
    if (!m_auth->isLoggedIn()) {
        QMessageBox::information(this, QStringLiteral("提示"), QStringLiteral("请先登录"));
        return;
    }

    ChangePasswordDialog dialog(this);
    if (dialog.exec() != QDialog::Accepted)
        return;

    if (dialog.newPassword() != dialog.confirmPassword()) {
        QMessageBox::warning(this, QStringLiteral("修改失败"), QStringLiteral("两次输入的新密码不一致"));
        return;
    }

    QString errorMessage;
    if (!m_auth->changePassword(dialog.oldPassword(), dialog.newPassword(), &errorMessage)) {
        QMessageBox::warning(this, QStringLiteral("修改失败"), errorMessage);
        return;
    }

    logMessage(QStringLiteral("密码修改成功"), QStringLiteral("SUCCESS"));
    QMessageBox::information(this, QStringLiteral("修改成功"), QStringLiteral("密码已更新"));
}

void MainWindow::onVisionServerSettingsTriggered()
{
    if (!m_auth->canAccessPlcSettings()) {
        QMessageBox::information(this, QStringLiteral("权限不足"),
                                 QStringLiteral("视觉服务器设置需要工程师或以上权限"));
        return;
    }

    const bool readOnly = !m_auth->canEditPlcSettings();
    VisionServerSettingsDialog dialog(readOnly, this);
    if (dialog.exec() == QDialog::Accepted) {
        VisionClientManager *manager = VisionClientManager::instance();
        manager->syncServers();
        updateVisionStatusSummary(manager->connectedCount(), manager->serverCount());
        logMessage(QStringLiteral("视觉服务器配置已保存，共 %1 个，已连接 %2 个")
                       .arg(dialog.servers().size())
                       .arg(manager->connectedCount()),
                   QStringLiteral("INFO"));
    }
}

void MainWindow::onPlcSettingsTriggered()
{
    if (!m_auth->canAccessPlcSettings()) {
        QMessageBox::information(this, QStringLiteral("权限不足"),
                                 QStringLiteral("PLC 通信设置需要工程师或以上权限"));
        return;
    }

    const bool readOnly = !m_auth->canEditPlcSettings();
    PlcSettingsDialog dialog(readOnly, this);
    if (dialog.exec() == QDialog::Accepted) {
        logMessage(QStringLiteral("PLC 通信设置已保存"), QStringLiteral("INFO"));
        if (AppSettings::instance()->plcConnectionEnabled())
            connectPlc();
        else if (PlcClient::instance()->isConnected())
            disconnectPlc();
    }
}

void MainWindow::onSerialSettingsTriggered()
{
    if (!m_auth->canAccessPlcSettings()) {
        QMessageBox::information(this, QStringLiteral("权限不足"),
                                 QStringLiteral("串口通信设置需要工程师或以上权限"));
        return;
    }

    const bool readOnly = !m_auth->canEditPlcSettings();
    SerialSettingsDialog dialog(readOnly, this);
    if (dialog.exec() == QDialog::Accepted) {
        logMessage(QStringLiteral("串口通信设置已保存"), QStringLiteral("INFO"));
        SerialClientManager::instance()->syncPorts();
        SerialClientManager::instance()->connectEnabledPorts();
    }
}

void MainWindow::onGlobalVariablesTriggered()
{
    if (!m_auth->canAccessPlcSettings()) {
        QMessageBox::information(this, QStringLiteral("权限不足"),
                                 QStringLiteral("全局变量管理需要工程师或以上权限"));
        return;
    }

    const bool readOnly = !m_auth->canEditPlcSettings();
    GlobalVariablesDialog dialog(readOnly, this);
    if (dialog.exec() == QDialog::Accepted)
        logMessage(QStringLiteral("全局变量配置已保存"), QStringLiteral("INFO"));
}

void MainWindow::onFlowSettingsTriggered()
{
    if (!m_auth->canAccessPlcSettings()) {
        QMessageBox::information(this, QStringLiteral("权限不足"),
                                 QStringLiteral("流程设置需要工程师或以上权限"));
        return;
    }

    const bool readOnly = !m_auth->canEditPlcSettings();
    if (!m_flowEditorWindow) {
        m_flowEditorWindow = new FlowEditorWindow(readOnly, this);
        m_flowEditorWindow->setAttribute(Qt::WA_DeleteOnClose);
        connect(m_flowEditorWindow, &FlowEditorWindow::destroyed, this, [this]() {
            m_flowEditorWindow = nullptr;
        });
    } else {
        m_flowEditorWindow->raise();
        m_flowEditorWindow->activateWindow();
        return;
    }

    m_flowEditorWindow->show();
    logMessage(QStringLiteral("已打开流程设置"), QStringLiteral("INFO"));
}

void MainWindow::onSystemSettingsTriggered()
{
    if (!m_auth->canAccessSystemSettings()) {
        QMessageBox::information(this, QStringLiteral("权限不足"),
                                 QStringLiteral("系统设置需要管理员权限"));
        return;
    }

    const bool readOnly = !m_auth->canEditSystemSettings();
    SystemSettingsDialog dialog(readOnly, this);
    connect(&dialog, &SystemSettingsDialog::layoutPreviewRequested, this, &MainWindow::rebuildImageGrid);
    if (dialog.exec() == QDialog::Accepted) {
        rebuildImageGrid(AppSettings::instance()->layoutRows(), AppSettings::instance()->layoutCols());
        logMessage(QStringLiteral("系统设置已保存，图像排列: %1")
                       .arg(layoutGridDisplayName(AppSettings::instance()->layoutRows(),
                                                  AppSettings::instance()->layoutCols())),
                   QStringLiteral("INFO"));
    } else {
        rebuildImageGrid(AppSettings::instance()->layoutRows(), AppSettings::instance()->layoutCols());
    }
}

void MainWindow::onAuthStateChanged(bool /*loggedIn*/)
{
    updateAuthUi();
    updatePermissionUi();
}

void MainWindow::onUserChanged(const QString & /*username*/, UserRole /*role*/)
{
    updateAuthUi();
    updatePermissionUi();
}

void MainWindow::logMessage(const QString &message, const QString &type)
{
    const QString timestamp = QDateTime::currentDateTime().toString(QStringLiteral("yyyy-MM-dd hh:mm:ss.zzz"));
    const QString logEntry = QStringLiteral("[%1] [%2] %3").arg(timestamp, type, message);

    QString color = QStringLiteral("#c8d8e8");
    if (type == QStringLiteral("ERROR"))
        color = QStringLiteral("#e07070");
    else if (type == QStringLiteral("SUCCESS"))
        color = QStringLiteral("#5dd39e");
    else if (type == QStringLiteral("WARNING"))
        color = QStringLiteral("#f0c060");
    else if (type == QStringLiteral("COMMAND"))
        color = QStringLiteral("#6ab0e0");

    ui->textLog->append(QStringLiteral("<span style='color:%1'>%2</span>").arg(color, logEntry.toHtmlEscaped()));

    QTextCursor cursor = ui->textLog->textCursor();
    cursor.movePosition(QTextCursor::End);
    ui->textLog->setTextCursor(cursor);
}

void MainWindow::setVisionStatusLabel(const QString &text, const QString &status)
{
    m_lblVisionStatus->setText(QStringLiteral("视觉: %1").arg(text));
    m_lblVisionStatus->setProperty("status", status);
    m_lblVisionStatus->style()->unpolish(m_lblVisionStatus);
    m_lblVisionStatus->style()->polish(m_lblVisionStatus);
}

void MainWindow::updateVisionStatusSummary(int connectedCount, int totalCount)
{
    const QString text = QStringLiteral("%1/%2 已连接").arg(connectedCount).arg(totalCount);
    const QString status = connectedCount > 0 ? QStringLiteral("connected") : QStringLiteral("disconnected");
    setVisionStatusLabel(text, status);
}

void MainWindow::updateSerialStatusSummary(int connectedCount, int totalCount)
{
    const QString text = QStringLiteral("%1/%2 已连接").arg(connectedCount).arg(totalCount);
    const QString status = connectedCount > 0 ? QStringLiteral("connected") : QStringLiteral("disconnected");
    setSerialStatusLabel(text, status);
}

void MainWindow::connectPlc()
{
    const AppSettings *settings = AppSettings::instance();
    if (settings->plcIp().trimmed().isEmpty()) {
        logMessage(QStringLiteral("PLC 未配置，请在设置中配置"), QStringLiteral("WARNING"));
        return;
    }

    QString errorMessage;
    if (!PlcClient::instance()->connectToPlc(settings->plcIp(), settings->plcRack(),
                                             settings->plcSlot(), &errorMessage)) {
        logMessage(QStringLiteral("PLC 连接失败: %1").arg(errorMessage), QStringLiteral("WARNING"));
        setPlcStatusLabel(QStringLiteral("未连接"), QStringLiteral("disconnected"));
        return;
    }

    logMessage(QStringLiteral("PLC 已连接 %1，触发变量轮询已启动").arg(settings->plcIp()),
               QStringLiteral("SUCCESS"));
    PlcFlowTriggerMonitor::instance()->start();
}

void MainWindow::disconnectPlc()
{
    PlcClient::instance()->disconnectFromPlc();
    logMessage(QStringLiteral("PLC 连接已关闭"), QStringLiteral("INFO"));
}

void MainWindow::connectSerial()
{
    SerialClientManager::instance()->connectEnabledPorts();
}

void MainWindow::setPlcStatusLabel(const QString &text, const QString &status)
{
    m_lblPlcStatus->setText(QStringLiteral("PLC: %1").arg(text));
    m_lblPlcStatus->setProperty("status", status);
    m_lblPlcStatus->style()->unpolish(m_lblPlcStatus);
    m_lblPlcStatus->style()->polish(m_lblPlcStatus);
}

void MainWindow::setSerialStatusLabel(const QString &text, const QString &status)
{
    m_lblSerialStatus->setText(QStringLiteral("串口: %1").arg(text));
    m_lblSerialStatus->setProperty("status", status);
    m_lblSerialStatus->style()->unpolish(m_lblSerialStatus);
    m_lblSerialStatus->style()->polish(m_lblSerialStatus);
}

void MainWindow::onClearLogClicked()
{
    ui->textLog->clear();
    logMessage(QStringLiteral("日志已清空"), QStringLiteral("INFO"));
}

void MainWindow::onClientResponse(const QJsonObject &response)
{
    const QString command = response.value(QStringLiteral("command")).toString();
    const bool success = response.value(QStringLiteral("success")).toBool();

    if (command == QStringLiteral("heartbeat"))
        return;

    // 流程运行中的视觉响应由 FlowRunner 处理，避免重复日志和误更新图像窗口
    if (FlowRunnerManager::instance()->isAnyRunning())
        return;

    if (!success) {
        const QString error = response.value(QStringLiteral("error")).toString(QStringLiteral("未知错误"));
        logMessage(QStringLiteral("[%1] 失败: %2").arg(command, error), QStringLiteral("ERROR"));
        return;
    }

    if (command == QStringLiteral("read_var")) {
        const QString varName = response.value(QStringLiteral("var_name")).toString();
        const QString varType = response.value(QStringLiteral("type")).toString();
        const QJsonValue varValue = response.value(QStringLiteral("var_value"));

        if (varType == QStringLiteral("image") || varType == QStringLiteral("mat")
            || (varValue.isString() && varValue.toString().length() > 100)) {
            const QByteArray imageData = QByteArray::fromBase64(varValue.toString().toUtf8());
            logMessage(QStringLiteral("读取 mat 变量 %1（%2 bytes，未自动显示，请用「显示界面」模块）")
                           .arg(varName)
                           .arg(imageData.size()),
                       QStringLiteral("INFO"));
        } else {
            logMessage(QStringLiteral("变量 %1 = %2").arg(varName, varValue.toVariant().toString()),
                       QStringLiteral("INFO"));
        }
    }
}

void MainWindow::displayImageAt(int windowIndex, const QByteArray &imageData, const QString &varName,
                                bool showResult, bool isOk)
{
    if (windowIndex < 0 || windowIndex >= m_imageViews.size()) {
        logMessage(QStringLiteral("显示失败: 窗口 %1 不存在（当前共 %2 个窗口）")
                       .arg(windowIndex + 1)
                       .arg(m_imageViews.size()),
                   QStringLiteral("ERROR"));
        return;
    }

    QPixmap pixmap;
    if (!pixmap.loadFromData(imageData)) {
        logMessage(QStringLiteral("图像解码失败: %1").arg(varName), QStringLiteral("ERROR"));
        return;
    }

    ImageViewWidget *view = m_imageViews.at(windowIndex);
    const bool firstFrame = !view->hasImage();
    view->setImage(pixmap, firstFrame);
    if (showResult)
        view->setResultState(isOk ? ImageResultState::Ok : ImageResultState::Ng);
    else
        view->setResultState(ImageResultState::None);

    if (windowIndex == 0) {
        m_lastPixmap = pixmap;
        m_hasLastPixmap = true;
    }

    if (showResult) {
        logMessage(QStringLiteral("窗口 %1 显示 %2 · %3")
                       .arg(windowIndex + 1)
                       .arg(varName.isEmpty() ? QStringLiteral("图像") : varName)
                       .arg(isOk ? QStringLiteral("OK") : QStringLiteral("NG")),
                   isOk ? QStringLiteral("SUCCESS") : QStringLiteral("WARNING"));
    }
}
