#ifndef SERIALCLIENT_H
#define SERIALCLIENT_H

#include <QObject>
#include <QString>

class QSerialPort;

class SerialClient : public QObject
{
    Q_OBJECT

public:
    explicit SerialClient(QObject *parent = nullptr);
    ~SerialClient();

    QString portId() const;
    void setPortId(const QString &portId);

    bool isConnected() const;
    QString portName() const;

    bool openPort(const QString &portName, int baudRate, int dataBits, const QString &parity,
                  const QString &stopBits, const QString &flowControl, QString *errorMessage = nullptr);
    void closePort();

    bool sendData(const QByteArray &data, QString *errorMessage = nullptr);
    QByteArray takeReceivedBuffer();

signals:
    void connectionChanged(bool connected);
    void dataReceived(const QByteArray &data);

private slots:
    void onReadyRead();

private:
    QString m_portId;
    QSerialPort *m_port;
    QByteArray m_receiveBuffer;
};

#endif // SERIALCLIENT_H
