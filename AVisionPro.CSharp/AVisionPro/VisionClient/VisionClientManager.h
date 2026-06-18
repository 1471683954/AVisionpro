#ifndef VISIONCLIENTMANAGER_H
#define VISIONCLIENTMANAGER_H

#include <QHash>
#include <QJsonObject>
#include <QObject>
#include <QString>
#include "Settings/VisionServerEntry.h"

class VisionClient;

struct VisionConnectResult {
    bool ok = false;
    QString error;
};

struct VisionSyncResult {
    bool ok = false;
    QString error;
    QJsonObject response;
};

Q_DECLARE_METATYPE(VisionConnectResult)
Q_DECLARE_METATYPE(VisionSyncResult)

class VisionClientManager : public QObject
{
    Q_OBJECT

public:
    static VisionClientManager *instance();

    void syncServers();
    void connectEnabledServers();

    VisionClient *clientForServer(const QString &serverId);
    bool isConnected(const QString &serverId) const;
    bool isConnecting(const QString &serverId) const;
    QString connectionStatusText(const QString &serverId) const;
    int connectedCount() const;
    int serverCount() const;

    void connectServer(const QString &serverId);
    void disconnectServer(const QString &serverId);
    void connectAll();
    void disconnectAll();

    void setServerConnectionEnabled(const QString &serverId, bool enabled, bool persist = true);

public slots:
    VisionConnectResult ensureServerConnected(const QString &serverId);
    QString sendCommandForServer(const QString &serverId, const QString &command, const QJsonObject &params);
    VisionSyncResult sendCommandSyncForServer(const QString &serverId, const QString &command,
                                              const QJsonObject &params, int timeoutMs);
    void clearServerReceiveBuffer(const QString &serverId);

signals:
    void serverConnectionChanged(const QString &serverId, bool connected);
    void serverStatusChanged(const QString &serverId, const QString &statusText);
    void connectionsSummaryChanged(int connectedCount, int totalCount);
    void clientResponseReceived(VisionClient *client, const QJsonObject &response);

private:
    explicit VisionClientManager(QObject *parent = nullptr);

    VisionClient *ensureClient(const VisionServerEntry &server);
    VisionServerEntry findServer(const QString &serverId) const;
    void updateSummary();
    void wireClient(VisionClient *client, const QString &serverId);
    void setLastStatus(const QString &serverId, const QString &statusText);

    QHash<QString, VisionClient *> m_clients;
    QHash<QString, QString> m_lastStatus;
};

#endif // VISIONCLIENTMANAGER_H
