#include "SerialHelper.h"
#include "AngleConverter.h"
#include "SerialClient.h"
#include "SerialClientManager.h"

#include <QRegExp>
#include <QtGlobal>

quint16 SerialHelper::crc16(const unsigned char *buf, int len)
{
    quint16 crc = 0xFFFF;
    for (int i = 0; i < len; ++i) {
        crc ^= static_cast<quint16>(buf[i]);
        for (int j = 0; j < 8; ++j) {
            if (crc & 1)
                crc = static_cast<quint16>((crc >> 1) ^ 0xA001);
            else
                crc = static_cast<quint16>(crc >> 1);
        }
    }
    return crc;
}

QByteArray SerialHelper::hexStringToByteArray(const QString &hexStr)
{
    QString cleaned = hexStr;
    cleaned.remove(QRegExp(QStringLiteral("[^a-fA-F0-9]")));
    QByteArray bytes;
    bytes.reserve(cleaned.length() / 2);
    for (int i = 0; i + 1 < cleaned.length(); i += 2)
        bytes.append(static_cast<char>(cleaned.mid(i, 2).toInt(nullptr, 16)));
    return bytes;
}

QByteArray SerialHelper::buildMotorFrame(float speed, double angle)
{
    const float speedPercent = qBound(0.0f, speed, 100.0f);
    const quint32 speedVal = static_cast<quint32>(qRound(speedPercent / 100.0f * AngleConverter::kMotorProtocolScale));
    const quint32 angleVal = AngleConverter::degreesToProtocolValue(angle);

    unsigned char frame[16] = {
        0x01, 0x64, 0x01,
        static_cast<unsigned char>((speedVal >> 24) & 0xFF),
        static_cast<unsigned char>((speedVal >> 16) & 0xFF),
        static_cast<unsigned char>((speedVal >> 8) & 0xFF),
        static_cast<unsigned char>((speedVal >> 0) & 0xFF),
        static_cast<unsigned char>((angleVal >> 24) & 0xFF),
        static_cast<unsigned char>((angleVal >> 16) & 0xFF),
        static_cast<unsigned char>((angleVal >> 8) & 0xFF),
        static_cast<unsigned char>((angleVal >> 0) & 0xFF),
        0x00, 0x00, 0x00,
        0x00, 0x00
    };

    const quint16 crc = crc16(frame, 14);
    frame[14] = static_cast<unsigned char>(crc & 0xFF);
    frame[15] = static_cast<unsigned char>((crc >> 8) & 0xFF);

    return QByteArray(reinterpret_cast<const char *>(frame), 16);
}

QString SerialHelper::formatFrameHex(const QByteArray &frame)
{
    QStringList parts;
    parts.reserve(frame.size());
    for (int i = 0; i < frame.size(); ++i)
        parts.append(QStringLiteral("%1").arg(static_cast<unsigned char>(frame.at(i)), 2, 16, QChar('0')).toUpper());
    return parts.join(QStringLiteral(" "));
}

bool SerialHelper::sendMotorCommand(const QString &portId, float speed, double angle,
                                    QString *errorMessage, QString *frameHex)
{
    const QByteArray frame = buildMotorFrame(speed, angle);
    if (frameHex)
        *frameHex = formatFrameHex(frame);

    SerialClientManager *manager = SerialClientManager::instance();

    auto trySend = [&](QString *err) -> bool {
        SerialClient *client = manager->clientForPort(portId);
        if (!client || !client->isConnected()) {
            if (err)
                *err = QStringLiteral("串口未连接");
            return false;
        }
        return client->sendData(frame, err);
    };

    if (!manager->isConnected(portId))
        manager->connectPort(portId);

    if (trySend(errorMessage))
        return true;

    manager->disconnectPort(portId);
    manager->connectPort(portId);

    QString retryError;
    if (trySend(&retryError))
        return true;

    if (errorMessage && errorMessage->isEmpty() && !retryError.isEmpty())
        *errorMessage = retryError;
    return false;
}
