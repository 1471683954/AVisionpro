#include "VisionClient.h"
#include <QEventLoop>
#include <QJsonDocument>
#include <QRandomGenerator>
#include <QDateTime>
#include <QDebug>
#include <QTimer>

VisionClient::VisionClient(QObject *parent)
    : QObject(parent)
    , m_socket(new QTcpSocket(this))
    , m_reconnectTimer(new QTimer(this))
    , m_heartbeatTimer(new QTimer(this))
    , m_port(8888)
    , m_isConnected(false)
    , m_autoReconnectEnabled(true)
    , m_userDisconnect(false)
{
    connect(m_socket, &QTcpSocket::connected, this, &VisionClient::onConnected);
    connect(m_socket, &QTcpSocket::disconnected, this, &VisionClient::onDisconnected);
    connect(m_socket, QOverload<QAbstractSocket::SocketError>::of(&QAbstractSocket::error),
            this, &VisionClient::onError);
    connect(m_socket, &QTcpSocket::readyRead, this, &VisionClient::onReadyRead);

    m_reconnectTimer->setInterval(RECONNECT_INTERVAL);
    m_reconnectTimer->setSingleShot(true);
    connect(m_reconnectTimer, &QTimer::timeout, this, &VisionClient::onReconnectTimer);

    m_heartbeatTimer->setInterval(HEARTBEAT_INTERVAL);
    connect(m_heartbeatTimer, &QTimer::timeout, this, [this]() {
        if (m_isConnected) {
            QJsonObject heartbeat;
            heartbeat[QStringLiteral("command")] = QStringLiteral("heartbeat");
            heartbeat[QStringLiteral("request_id")] = generateRequestId();
            sendRequest(heartbeat);
        }
    });
}

VisionClient::~VisionClient()
{
    disconnect();
}

void VisionClient::setAutoReconnect(bool enabled)
{
    m_autoReconnectEnabled = enabled;
    if (!enabled)
        m_reconnectTimer->stop();
}

bool VisionClient::autoReconnect() const
{
    return m_autoReconnectEnabled;
}

void VisionClient::connectToServer(const QString &host, quint16 port)
{
    m_host = host;
    m_port = port;
    connectToServer();
}

void VisionClient::connectToServer()
{
    if (m_isConnected) {
        qWarning() << "[VisionClient] 已经连接到服务器";
        return;
    }

    m_userDisconnect = false;
    qDebug() << "[VisionClient] 正在连接到服务器:" << m_host << ":" << m_port;
    m_socket->connectToHost(m_host, m_port);
    emit statusChanged(QStringLiteral("正在连接..."));
}

void VisionClient::disconnect()
{
    m_userDisconnect = true;
    m_reconnectTimer->stop();
    m_heartbeatTimer->stop();

    if (m_socket->state() == QAbstractSocket::ConnectedState)
        m_socket->disconnectFromHost();
    else if (m_socket->state() != QAbstractSocket::UnconnectedState)
        m_socket->abort();

    m_isConnected = false;
    m_receiveBuffer.clear();
    emit statusChanged(QStringLiteral("已断开连接"));
}

QString VisionClient::sendCommand(const QString &command, const QJsonObject &params)
{
    if (!m_isConnected) {
        const QString error = QStringLiteral("未连接到服务器，无法发送命令: %1").arg(command);
        qWarning() << "[VisionClient]" << error;
        emit errorOccurred(error);
        return QString();
    }

    const QString requestId = generateRequestId();
    QJsonObject request;
    request[QStringLiteral("command")] = command;
    request[QStringLiteral("request_id")] = requestId;

    if (!params.isEmpty())
        request[QStringLiteral("params")] = params;

    sendRequest(request);
    return requestId;
}

bool VisionClient::sendCommandSync(const QString &command, QJsonObject *response,
                                   const QJsonObject &params, int timeoutMs)
{
    if (!m_isConnected)
        return false;

    QEventLoop loop;
    QTimer timer;
    timer.setSingleShot(true);

    QString requestId;
    QJsonObject result;
    bool received = false;

    const QMetaObject::Connection connection = connect(
        this, &VisionClient::responseReceived, &loop, [&](const QJsonObject &obj) {
            if (obj.value(QStringLiteral("request_id")).toString() != requestId)
                return;

            const QString cmd = obj.value(QStringLiteral("command")).toString();
            if (!cmd.isEmpty() && cmd != command)
                return;

            result = obj;
            received = true;
            loop.quit();
        });

    connect(&timer, &QTimer::timeout, &loop, &QEventLoop::quit);

    requestId = sendCommand(command, params);
    if (requestId.isEmpty()) {
        QObject::disconnect(connection);
        return false;
    }

    timer.start(timeoutMs);
    loop.exec();
    QObject::disconnect(connection);

    if (!received)
        return false;

    if (response)
        *response = result;
    return true;
}

void VisionClient::sendRequest(const QJsonObject &request)
{
    QByteArray data = QJsonDocument(request).toJson(QJsonDocument::Compact);
    data.append('\n');

    qDebug() << "[VisionClient] 发送请求:" << QString::fromUtf8(data);
    m_socket->write(data);
}

QString VisionClient::generateRequestId()
{
    return QStringLiteral("req_%1_%2")
        .arg(QDateTime::currentMSecsSinceEpoch())
        .arg(QRandomGenerator::global()->bounded(1000, 9999));
}

void VisionClient::processResponse(const QByteArray &data)
{
    QJsonParseError error;
    const QJsonDocument doc = QJsonDocument::fromJson(data, &error);

    if (error.error != QJsonParseError::NoError) {
        const QString errorMsg = QStringLiteral("JSON解析错误: %1").arg(error.errorString());
        qWarning() << "[VisionClient]" << errorMsg;
        emit errorOccurred(errorMsg);
        return;
    }

    if (!doc.isObject()) {
        const QString errorMsg = QStringLiteral("响应不是有效的JSON对象");
        qWarning() << "[VisionClient]" << errorMsg;
        emit errorOccurred(errorMsg);
        return;
    }

    const QJsonObject response = doc.object();
    qDebug() << "[VisionClient] 收到响应:" << response;
    emit responseReceived(response);
}

void VisionClient::onConnected()
{
    qDebug() << "[VisionClient] 已连接到服务器";
    m_isConnected = true;
    m_lastError.clear();
    m_receiveBuffer.clear();

    m_heartbeatTimer->start();

    emit connected();
    emit statusChanged(QStringLiteral("已连接"));
}

void VisionClient::onDisconnected()
{
    qDebug() << "[VisionClient] 与服务器断开连接";
    m_isConnected = false;
    m_heartbeatTimer->stop();
    m_receiveBuffer.clear();

    emit disconnected();
    emit statusChanged(QStringLiteral("连接断开"));

    if (m_autoReconnectEnabled && !m_userDisconnect) {
        qDebug() << "[VisionClient] 将在" << RECONNECT_INTERVAL << "毫秒后尝试重连";
        m_reconnectTimer->start();
    }

    m_userDisconnect = false;
}

void VisionClient::onError(QAbstractSocket::SocketError socketError)
{
    Q_UNUSED(socketError)

    const QString error = m_socket->errorString();
    m_lastError = error;

    qWarning() << "[VisionClient] Socket错误:" << error;
    emit errorOccurred(error);

    if (socketError == QAbstractSocket::ConnectionRefusedError)
        emit statusChanged(QStringLiteral("连接被拒绝"));
    else if (socketError == QAbstractSocket::NetworkError)
        emit statusChanged(QStringLiteral("网络错误"));
    else
        emit statusChanged(QStringLiteral("连接错误"));
}

void VisionClient::onReadyRead()
{
    m_receiveBuffer.append(m_socket->readAll());

    int newlinePos = -1;
    while ((newlinePos = m_receiveBuffer.indexOf('\n')) != -1) {
        const QByteArray message = m_receiveBuffer.left(newlinePos);
        m_receiveBuffer.remove(0, newlinePos + 1);

        if (!message.isEmpty())
            processResponse(message);
    }
}

void VisionClient::onReconnectTimer()
{
    qDebug() << "[VisionClient] 尝试重新连接...";
    connectToServer();
}

void VisionClient::clearReceiveBuffer()
{
    m_receiveBuffer.clear();
}

bool VisionClient::isConnected() const
{
    return m_isConnected;
}

bool VisionClient::isConnecting() const
{
    const QAbstractSocket::SocketState state = m_socket->state();
    return state == QAbstractSocket::HostLookupState
        || state == QAbstractSocket::ConnectingState;
}

QString VisionClient::getLastError() const
{
    return m_lastError;
}

QString VisionClient::getServerAddress() const
{
    return m_host;
}

quint16 VisionClient::getServerPort() const
{
    return m_port;
}
