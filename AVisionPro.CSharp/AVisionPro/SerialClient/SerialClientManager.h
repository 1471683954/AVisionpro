#ifndef SERIALCLIENTMANAGER_H
#define SERIALCLIENTMANAGER_H

#include <QHash>
#include <QObject>
#include <QString>
#include "Settings/SerialPortEntry.h"

class SerialClient;

class SerialClientManager : public QObject
{
    Q_OBJECT

public:
    static SerialClientManager *instance();

    void syncPorts();
    void connectEnabledPorts();

    SerialClient *clientForPort(const QString &portId);
    bool isConnected(const QString &portId) const;
    QString connectionStatusText(const QString &portId) const;
    int connectedCount() const;
    int portCount() const;

    void connectPort(const QString &portId);
    void disconnectPort(const QString &portId);
    void connectAll();
    void disconnectAll();

    void setPortConnectionEnabled(const QString &portId, bool enabled, bool persist = true);

signals:
    void portConnectionChanged(const QString &portId, bool connected);
    void portDataReceived(const QString &portId, const QByteArray &data);
    void connectionsSummaryChanged(int connectedCount, int totalCount);

private:
    explicit SerialClientManager(QObject *parent = nullptr);

    SerialClient *ensureClient(const SerialPortEntry &entry);
    SerialPortEntry findPort(const QString &portId) const;
    void updateSummary();
    void wireClient(SerialClient *client, const QString &portId);

    QHash<QString, SerialClient *> m_clients;
};

#endif // SERIALCLIENTMANAGER_H
