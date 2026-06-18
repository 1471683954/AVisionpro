#ifndef SERIALPORTENTRY_H
#define SERIALPORTENTRY_H

#include <QString>
#include <QUuid>

struct SerialPortEntry
{
    QString id;
    QString name;
    QString portName;
    int baudRate;
    int dataBits;
    QString parity;
    QString stopBits;
    QString flowControl;
    bool connectionEnabled;
    double currentAngle;

    SerialPortEntry()
        : baudRate(9600)
        , dataBits(8)
        , parity(QStringLiteral("none"))
        , stopBits(QStringLiteral("1"))
        , flowControl(QStringLiteral("none"))
        , connectionEnabled(false)
        , currentAngle(0.0)
    {
    }

    static SerialPortEntry createDefault()
    {
        SerialPortEntry entry;
        entry.id = QUuid::createUuid().toString(QUuid::WithoutBraces);
        entry.name = QStringLiteral("串口1");
        entry.portName = QStringLiteral("ttyUSB0");
        return entry;
    }

    QString displayText() const
    {
        return QStringLiteral("%1 (%2 @ %3)").arg(name, portName).arg(baudRate);
    }
};

#endif // SERIALPORTENTRY_H
