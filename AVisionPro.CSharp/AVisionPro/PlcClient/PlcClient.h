#ifndef PLCCLIENT_H
#define PLCCLIENT_H

#include <QMutex>
#include <QObject>
#include <QString>
#include "Settings/PlcVariableEntry.h"

class PlcClient : public QObject
{
    Q_OBJECT

public:
    static PlcClient *instance();

    bool isConnected() const;
    QString connectedIp() const;

    bool connectToPlc(const QString &ip, int rack, int slot, QString *errorMessage = nullptr);
    void disconnectFromPlc();

    bool readVariable(const PlcVariableEntry &entry, QString *value, QString *errorMessage = nullptr);
    bool writeVariable(const PlcVariableEntry &entry, const QString &value, QString *errorMessage = nullptr);

signals:
    void connectionChanged(bool connected);

private:
    explicit PlcClient(QObject *parent = nullptr);
    ~PlcClient();

    void *m_client;
    bool m_connected;
    QString m_connectedIp;
    mutable QMutex m_ioMutex;
};

#endif // PLCCLIENT_H
