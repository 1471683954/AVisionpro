#include "PlcClient.h"

#include "snap7.h"

#include <QMutex>
#include <QtEndian>
#include <cstring>
#include <QVector>

namespace {

qint16 readInt16BE(const uint8_t *data, int size)
{
    if (size <= 0)
        return 0;
    if (size < static_cast<int>(sizeof(qint16)))
        return static_cast<qint16>(data[0]);
    return qFromBigEndian<qint16>(data);
}

qint32 readInt32BE(const uint8_t *data, int size)
{
    if (size <= 0)
        return 0;
    if (size < static_cast<int>(sizeof(qint32)))
        return readInt16BE(data, size);
    return qFromBigEndian<qint32>(data);
}

float readFloatBE(const uint8_t *data, int size)
{
    if (size < static_cast<int>(sizeof(float)))
        return 0.0f;
    return qFromBigEndian<float>(data);
}

void writeInt16BE(uint8_t *data, int size, qint16 val)
{
    if (size >= static_cast<int>(sizeof(qint16)))
        qToBigEndian(val, data);
    else if (size == 1)
        data[0] = static_cast<uint8_t>(val & 0xFF);
}

void writeInt32BE(uint8_t *data, int size, qint32 val)
{
    if (size >= static_cast<int>(sizeof(qint32)))
        qToBigEndian(val, data);
    else if (size >= static_cast<int>(sizeof(qint16)))
        writeInt16BE(data, size, static_cast<qint16>(val));
    else if (size == 1)
        data[0] = static_cast<uint8_t>(val & 0xFF);
}

void writeFloatBE(uint8_t *data, int size, float val)
{
    if (size >= static_cast<int>(sizeof(float)))
        qToBigEndian(val, data);
}

// Siemens S7 STRING: [0]=maxLen, [1]=curLen, [2..]=data (no trailing '\0')
QString readS7String(const uint8_t *data, int size)
{
    if (size >= 2) {
        const int maxLen = qMax(0, size - 2);
        const int curLen = qMin(static_cast<int>(data[1]), maxLen);
        if (curLen > 0)
            return QString::fromUtf8(reinterpret_cast<const char *>(data + 2), curLen);
        return QString();
    }

    const QByteArray raw(reinterpret_cast<const char *>(data), size);
    const int nullPos = raw.indexOf('\0');
    const QByteArray text = nullPos >= 0 ? raw.left(nullPos) : raw;
    return QString::fromUtf8(text);
}

void writeS7String(uint8_t *data, int size, const QString &value)
{
    if (size <= 0)
        return;

    const QByteArray raw = value.toUtf8();
    if (size >= 2) {
        const int maxLen = size - 2;
        const int curLen = qMin(raw.size(), maxLen);
        data[0] = static_cast<uint8_t>(maxLen);
        data[1] = static_cast<uint8_t>(curLen);
        if (curLen > 0)
            memcpy(data + 2, raw.constData(), curLen);
        return;
    }

    const int copyLen = qMin(raw.size(), size);
    if (copyLen > 0)
        memcpy(data, raw.constData(), copyLen);
}

} // namespace

PlcClient *PlcClient::instance()
{
    static PlcClient s_instance;
    return &s_instance;
}

PlcClient::PlcClient(QObject *parent)
    : QObject(parent)
    , m_client(nullptr)
    , m_connected(false)
{
    m_client = Cli_Create();
}

PlcClient::~PlcClient()
{
    disconnectFromPlc();
    if (m_client) {
        Cli_Destroy(m_client);
        m_client = nullptr;
    }
}

bool PlcClient::isConnected() const
{
    return m_connected;
}

QString PlcClient::connectedIp() const
{
    return m_connectedIp;
}

bool PlcClient::connectToPlc(const QString &ip, int rack, int slot, QString *errorMessage)
{
    if (ip.trimmed().isEmpty()) {
        if (errorMessage)
            *errorMessage = QStringLiteral("PLC IP 地址不能为空");
        return false;
    }

    if (!m_client)
        m_client = Cli_Create();

    if (m_connected)
        disconnectFromPlc();

    const int ret = Cli_ConnectTo(m_client, ip.trimmed().toUtf8().constData(), rack, slot);
    if (ret != 0) {
        if (errorMessage)
            *errorMessage = QStringLiteral("PLC 连接失败，错误码: %1").arg(ret);
        return false;
    }

    m_connected = true;
    m_connectedIp = ip.trimmed();
    emit connectionChanged(true);
    return true;
}

void PlcClient::disconnectFromPlc()
{
    if (!m_client)
        return;

    if (m_connected) {
        Cli_Disconnect(m_client);
        m_connected = false;
        m_connectedIp.clear();
        emit connectionChanged(false);
    }
}

bool PlcClient::readVariable(const PlcVariableEntry &entry, QString *value, QString *errorMessage)
{
    QMutexLocker lock(&m_ioMutex);
    if (!m_connected || !m_client) {
        if (errorMessage)
            *errorMessage = QStringLiteral("PLC 未连接");
        return false;
    }

    const int size = qMax(1, entry.byteSize);
    QVector<uint8_t> buffer(size, 0);
    const int ret = Cli_DBRead(m_client, entry.dbNumber, entry.offset, size, buffer.data());
    if (ret != 0) {
        if (errorMessage)
            *errorMessage = QStringLiteral("读取失败，错误码: %1").arg(ret);
        return false;
    }

    switch (entry.dataType) {
    case PlcDataType::Int32:
        if (value)
            *value = QString::number(readInt32BE(buffer.constData(), size));
        break;
    case PlcDataType::Float:
        if (value)
            *value = QString::number(static_cast<double>(readFloatBE(buffer.constData(), size)), 'f', 3);
        break;
    case PlcDataType::Bool: {
        if (value)
            *value = buffer.at(0) ? QStringLiteral("true") : QStringLiteral("false");
        break;
    }
    case PlcDataType::String: {
        if (value)
            *value = readS7String(buffer.constData(), size);
        break;
    }
    default:
        if (value)
            *value = QString::number(readInt16BE(buffer.constData(), size));
        break;
    }

    return true;
}

bool PlcClient::writeVariable(const PlcVariableEntry &entry, const QString &value, QString *errorMessage)
{
    QMutexLocker lock(&m_ioMutex);
    if (!m_connected || !m_client) {
        if (errorMessage)
            *errorMessage = QStringLiteral("PLC 未连接");
        return false;
    }

    const int size = qMax(1, entry.byteSize);
    QVector<uint8_t> buffer(size, 0);

    switch (entry.dataType) {
    case PlcDataType::Int32:
        writeInt32BE(buffer.data(), size, value.toInt());
        break;
    case PlcDataType::Float:
        writeFloatBE(buffer.data(), size, value.toFloat());
        break;
    case PlcDataType::Bool: {
        const QString trimmed = value.trimmed().toLower();
        buffer[0] = (trimmed == QStringLiteral("1") || trimmed == QStringLiteral("true")
                     || trimmed == QStringLiteral("on") || trimmed == QStringLiteral("yes"))
                        ? 1
                        : 0;
        break;
    }
    case PlcDataType::String: {
        writeS7String(buffer.data(), size, value);
        break;
    }
    default:
        writeInt16BE(buffer.data(), size, static_cast<qint16>(value.toShort()));
        break;
    }

    const int ret = Cli_DBWrite(m_client, entry.dbNumber, entry.offset, size, buffer.data());
    if (ret != 0) {
        if (errorMessage)
            *errorMessage = QStringLiteral("写入失败，错误码: %1").arg(ret);
        return false;
    }

    return true;
}
