#ifndef VISIONCLIENT_H
#define VISIONCLIENT_H

#include <QObject>
#include <QTcpSocket>
#include <QJsonObject>
#include <QTimer>

class VisionClient : public QObject
{
    Q_OBJECT

public:
    explicit VisionClient(QObject *parent = nullptr);
    ~VisionClient();

    void connectToServer(const QString &host, quint16 port);
    void connectToServer();
    void disconnect();

    QString sendCommand(const QString &command, const QJsonObject &params = QJsonObject());
    bool sendCommandSync(const QString &command, QJsonObject *response,
                         const QJsonObject &params = QJsonObject(),
                         int timeoutMs = 15000);

    void setAutoReconnect(bool enabled);
    bool autoReconnect() const;

    void clearReceiveBuffer();

    bool isConnected() const;
    bool isConnecting() const;
    QString getLastError() const;
    QString getServerAddress() const;
    quint16 getServerPort() const;

signals:
    void connected();
    void disconnected();
    void errorOccurred(const QString &error);
    void responseReceived(const QJsonObject &response);
    void statusChanged(const QString &status);

private slots:
    void onConnected();
    void onDisconnected();
    void onError(QAbstractSocket::SocketError socketError);
    void onReadyRead();
    void onReconnectTimer();

private:
    void sendRequest(const QJsonObject &request);
    QString generateRequestId();
    void processResponse(const QByteArray &data);

    QTcpSocket *m_socket;
    QTimer *m_reconnectTimer;
    QTimer *m_heartbeatTimer;

    QString m_host;
    quint16 m_port;
    bool m_isConnected;
    bool m_autoReconnectEnabled;
    bool m_userDisconnect;
    QString m_lastError;
    QByteArray m_receiveBuffer;

    static const int HEARTBEAT_INTERVAL = 5000;
    static const int RECONNECT_INTERVAL = 3000;
};

#endif // VISIONCLIENT_H
