#include "SerialClientManager.h"
#include "SerialClient.h"
#include "Settings/AppSettings.h"

#include <QSet>

SerialClientManager *SerialClientManager::instance()
{
    static SerialClientManager s_instance;
    return &s_instance;
}

SerialClientManager::SerialClientManager(QObject *parent)
    : QObject(parent)
{
}

void SerialClientManager::syncPorts()
{
    QSet<QString> validIds;
    for (const SerialPortEntry &entry : AppSettings::instance()->serialPorts())
        validIds.insert(entry.id);

    for (auto it = m_clients.begin(); it != m_clients.end();) {
        if (!validIds.contains(it.key())) {
            it.value()->closePort();
            it.value()->deleteLater();
            it = m_clients.erase(it);
        } else {
            ++it;
        }
    }

    updateSummary();
}

void SerialClientManager::connectEnabledPorts()
{
    syncPorts();
    for (const SerialPortEntry &entry : AppSettings::instance()->serialPorts()) {
        if (entry.connectionEnabled)
            connectPort(entry.id);
    }
}

SerialClient *SerialClientManager::clientForPort(const QString &portId)
{
    const SerialPortEntry entry = findPort(portId);
    if (entry.id.isEmpty())
        return nullptr;
    return ensureClient(entry);
}

bool SerialClientManager::isConnected(const QString &portId) const
{
    SerialClient *client = m_clients.value(portId, nullptr);
    return client && client->isConnected();
}

QString SerialClientManager::connectionStatusText(const QString &portId) const
{
    if (isConnected(portId))
        return QStringLiteral("已连接");
    return QStringLiteral("未连接");
}

int SerialClientManager::connectedCount() const
{
    int count = 0;
    for (SerialClient *client : m_clients) {
        if (client && client->isConnected())
            ++count;
    }
    return count;
}

int SerialClientManager::portCount() const
{
    return AppSettings::instance()->serialPorts().size();
}

void SerialClientManager::connectPort(const QString &portId)
{
    const SerialPortEntry entry = findPort(portId);
    if (entry.id.isEmpty() || entry.portName.trimmed().isEmpty())
        return;

    SerialClient *client = ensureClient(entry);

    if (client->isConnected() && client->portName() == entry.portName)
        return;

    if (client->isConnected())
        client->closePort();

    QString errorMessage;
    if (!client->openPort(entry.portName,
                          entry.baudRate,
                          entry.dataBits,
                          entry.parity,
                          entry.stopBits,
                          entry.flowControl,
                          &errorMessage)) {
        emit portConnectionChanged(portId, false);
        updateSummary();
        return;
    }

    setPortConnectionEnabled(portId, true, true);
    emit portConnectionChanged(portId, true);
    updateSummary();
}

void SerialClientManager::disconnectPort(const QString &portId)
{
    SerialClient *client = m_clients.value(portId, nullptr);
    if (client)
        client->closePort();

    setPortConnectionEnabled(portId, false, true);
    emit portConnectionChanged(portId, false);
    updateSummary();
}

void SerialClientManager::connectAll()
{
    for (const SerialPortEntry &entry : AppSettings::instance()->serialPorts())
        connectPort(entry.id);
}

void SerialClientManager::disconnectAll()
{
    for (const SerialPortEntry &entry : AppSettings::instance()->serialPorts())
        disconnectPort(entry.id);
}

void SerialClientManager::setPortConnectionEnabled(const QString &portId, bool enabled, bool persist)
{
    if (!persist)
        return;

    AppSettings *settings = AppSettings::instance();
    QVector<SerialPortEntry> ports = settings->serialPorts();
    for (SerialPortEntry &entry : ports) {
        if (entry.id == portId) {
            entry.connectionEnabled = enabled;
            settings->setSerialPorts(ports);
            settings->save();
            return;
        }
    }
}

SerialClient *SerialClientManager::ensureClient(const SerialPortEntry &entry)
{
    SerialClient *client = m_clients.value(entry.id, nullptr);
    if (!client) {
        client = new SerialClient(this);
        client->setPortId(entry.id);
        wireClient(client, entry.id);
        m_clients.insert(entry.id, client);
    }
    return client;
}

SerialPortEntry SerialClientManager::findPort(const QString &portId) const
{
    for (const SerialPortEntry &entry : AppSettings::instance()->serialPorts()) {
        if (entry.id == portId)
            return entry;
    }
    return SerialPortEntry();
}

void SerialClientManager::updateSummary()
{
    emit connectionsSummaryChanged(connectedCount(), portCount());
}

void SerialClientManager::wireClient(SerialClient *client, const QString &portId)
{
    connect(client, &SerialClient::connectionChanged, this, [this, portId](bool connected) {
        emit portConnectionChanged(portId, connected);
        updateSummary();
    });
    connect(client, &SerialClient::dataReceived, this, [this, portId](const QByteArray &data) {
        emit portDataReceived(portId, data);
    });
}
