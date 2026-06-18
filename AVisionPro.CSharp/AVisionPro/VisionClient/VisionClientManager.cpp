#include "VisionClientManager.h"
#include "VisionClient.h"
#include "Settings/AppSettings.h"

#include <QEventLoop>
#include <QJsonObject>
#include <QSet>
#include <QTimer>

VisionClientManager *VisionClientManager::instance()
{
    static VisionClientManager s_instance;
    return &s_instance;
}

VisionClientManager::VisionClientManager(QObject *parent)
    : QObject(parent)
{
}

void VisionClientManager::syncServers()
{
    QSet<QString> validIds;
    for (const VisionServerEntry &server : AppSettings::instance()->visionServers())
        validIds.insert(server.id);

    for (auto it = m_clients.begin(); it != m_clients.end();) {
        if (!validIds.contains(it.key())) {
            it.value()->disconnect();
            it.value()->deleteLater();
            it = m_clients.erase(it);
        } else {
            ++it;
        }
    }

    updateSummary();
}

void VisionClientManager::connectEnabledServers()
{
    syncServers();
    for (const VisionServerEntry &server : AppSettings::instance()->visionServers()) {
        if (server.connectionEnabled)
            connectServer(server.id);
    }
}

VisionClient *VisionClientManager::clientForServer(const QString &serverId)
{
    const VisionServerEntry server = findServer(serverId);
    if (server.id.isEmpty())
        return nullptr;
    return ensureClient(server);
}

bool VisionClientManager::isConnected(const QString &serverId) const
{
    VisionClient *client = m_clients.value(serverId, nullptr);
    return client && client->isConnected();
}

bool VisionClientManager::isConnecting(const QString &serverId) const
{
    VisionClient *client = m_clients.value(serverId, nullptr);
    return client && client->isConnecting();
}

QString VisionClientManager::connectionStatusText(const QString &serverId) const
{
    if (isConnected(serverId))
        return QStringLiteral("已连接");
    if (isConnecting(serverId))
        return QStringLiteral("连接中...");

    const QString lastStatus = m_lastStatus.value(serverId);
    if (lastStatus.contains(QStringLiteral("拒绝"))
        || lastStatus.contains(QStringLiteral("错误"))
        || lastStatus.contains(QStringLiteral("网络"))) {
        return lastStatus;
    }
    return QStringLiteral("未连接");
}

int VisionClientManager::connectedCount() const
{
    int count = 0;
    for (VisionClient *client : m_clients) {
        if (client && client->isConnected())
            ++count;
    }
    return count;
}

int VisionClientManager::serverCount() const
{
    return AppSettings::instance()->visionServers().size();
}

void VisionClientManager::connectServer(const QString &serverId)
{
    const VisionServerEntry server = findServer(serverId);
    if (server.id.isEmpty() || server.host.isEmpty() || server.port == 0)
        return;

    VisionClient *client = ensureClient(server);
    client->setAutoReconnect(server.autoReconnect);

    if (client->isConnected()
        && client->getServerAddress() == server.host
        && client->getServerPort() == server.port) {
        setServerConnectionEnabled(serverId, true, true);
        return;
    }

    if (client->isConnected())
        client->disconnect();

    client->connectToServer(server.host, server.port);
    setLastStatus(serverId, QStringLiteral("正在连接..."));
    setServerConnectionEnabled(serverId, true, true);
}

void VisionClientManager::disconnectServer(const QString &serverId)
{
    VisionClient *client = m_clients.value(serverId, nullptr);
    if (client)
        client->disconnect();
    setLastStatus(serverId, QStringLiteral("已断开连接"));
    setServerConnectionEnabled(serverId, false, true);
}

void VisionClientManager::connectAll()
{
    for (const VisionServerEntry &server : AppSettings::instance()->visionServers())
        connectServer(server.id);
}

void VisionClientManager::disconnectAll()
{
    for (const VisionServerEntry &server : AppSettings::instance()->visionServers())
        disconnectServer(server.id);
}

void VisionClientManager::setServerConnectionEnabled(const QString &serverId, bool enabled, bool persist)
{
    if (!persist)
        return;

    AppSettings *settings = AppSettings::instance();
    QVector<VisionServerEntry> servers = settings->visionServers();
    bool changed = false;
    for (VisionServerEntry &server : servers) {
        if (server.id == serverId && server.connectionEnabled != enabled) {
            server.connectionEnabled = enabled;
            changed = true;
            break;
        }
    }
    if (changed) {
        settings->setVisionServers(servers);
        settings->save();
    }
}

VisionConnectResult VisionClientManager::ensureServerConnected(const QString &serverId)
{
    VisionConnectResult result;
    const VisionServerEntry server = findServer(serverId);
    if (server.id.isEmpty()) {
        result.error = QStringLiteral("视觉服务器不存在");
        return result;
    }

    VisionClient *client = ensureClient(server);
    if (!client) {
        result.error = QStringLiteral("视觉客户端不可用");
        return result;
    }

    if (client->isConnected()
        && client->getServerAddress() == server.host
        && client->getServerPort() == server.port) {
        result.ok = true;
        return result;
    }

    connectServer(server.id);

    QEventLoop loop;
    QTimer timer;
    timer.setSingleShot(true);
    bool connected = false;

    QMetaObject::Connection conn = connect(client, &VisionClient::connected, &loop, [&]() {
        connected = true;
        loop.quit();
    });
    connect(&timer, &QTimer::timeout, &loop, &QEventLoop::quit);
    timer.start(5000);
    loop.exec();
    disconnect(conn);

    if (!connected) {
        result.error = QStringLiteral("连接 %1 超时").arg(server.displayText());
        return result;
    }

    result.ok = true;
    return result;
}

QString VisionClientManager::sendCommandForServer(const QString &serverId, const QString &command,
                                                  const QJsonObject &params)
{
    VisionClient *client = clientForServer(serverId);
    if (!client)
        return QString();
    return client->sendCommand(command, params);
}

VisionSyncResult VisionClientManager::sendCommandSyncForServer(const QString &serverId, const QString &command,
                                                               const QJsonObject &params, int timeoutMs)
{
    VisionSyncResult result;
    VisionClient *client = clientForServer(serverId);
    if (!client) {
        result.error = QStringLiteral("视觉客户端不可用");
        return result;
    }

    if (!client->sendCommandSync(command, &result.response, params, timeoutMs)) {
        result.error = QStringLiteral("视觉命令超时");
        return result;
    }

    result.ok = true;
    return result;
}

void VisionClientManager::clearServerReceiveBuffer(const QString &serverId)
{
    VisionClient *client = m_clients.value(serverId, nullptr);
    if (client)
        client->clearReceiveBuffer();
}

VisionClient *VisionClientManager::ensureClient(const VisionServerEntry &server)
{
    VisionClient *client = m_clients.value(server.id, nullptr);
    if (!client) {
        client = new VisionClient(this);
        m_clients.insert(server.id, client);
        wireClient(client, server.id);
    }
    return client;
}

VisionServerEntry VisionClientManager::findServer(const QString &serverId) const
{
    for (const VisionServerEntry &server : AppSettings::instance()->visionServers()) {
        if (server.id == serverId)
            return server;
    }
    return VisionServerEntry();
}

void VisionClientManager::updateSummary()
{
    emit connectionsSummaryChanged(connectedCount(), serverCount());
}

void VisionClientManager::setLastStatus(const QString &serverId, const QString &statusText)
{
    m_lastStatus.insert(serverId, statusText);
    emit serverStatusChanged(serverId, statusText);
}

void VisionClientManager::wireClient(VisionClient *client, const QString &serverId)
{
    connect(client, &VisionClient::connected, this, [this, serverId]() {
        setLastStatus(serverId, QStringLiteral("已连接"));
        emit serverConnectionChanged(serverId, true);
        updateSummary();
    });
    connect(client, &VisionClient::disconnected, this, [this, serverId]() {
        const QString last = m_lastStatus.value(serverId);
        if (last == QStringLiteral("已连接") || last == QStringLiteral("正在连接..."))
            setLastStatus(serverId, QStringLiteral("未连接"));
        emit serverConnectionChanged(serverId, false);
        updateSummary();
    });
    connect(client, &VisionClient::statusChanged, this, [this, serverId](const QString &statusText) {
        setLastStatus(serverId, statusText);
    });
    connect(client, &VisionClient::errorOccurred, this, [this, serverId, client](const QString &) {
        if (!client->isConnected() && !client->isConnecting()) {
            emit serverConnectionChanged(serverId, false);
            updateSummary();
        }
    });
    connect(client, &VisionClient::responseReceived, this,
            [this, client](const QJsonObject &response) {
                emit clientResponseReceived(client, response);
            });
}
