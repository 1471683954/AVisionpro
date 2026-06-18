#ifndef VISIONSERVERENTRY_H
#define VISIONSERVERENTRY_H

#include <QString>
#include <QUuid>

struct VisionServerEntry
{
    QString id;
    QString name;
    QString host;
    quint16 port;
    bool autoReconnect;
    bool connectionEnabled;

    VisionServerEntry()
        : port(8888)
        , autoReconnect(true)
        , connectionEnabled(false)
    {
    }

    static VisionServerEntry createDefault()
    {
        VisionServerEntry entry;
        entry.id = QUuid::createUuid().toString(QUuid::WithoutBraces);
        entry.name = QStringLiteral("默认服务器");
        entry.host = QStringLiteral("127.0.0.1");
        entry.port = 8888;
        entry.autoReconnect = true;
        return entry;
    }

    QString addressText() const
    {
        return QStringLiteral("%1:%2").arg(host).arg(port);
    }

    QString displayText() const
    {
        return QStringLiteral("%1 (%2)").arg(name, addressText());
    }
};

#endif // VISIONSERVERENTRY_H
