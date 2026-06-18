#include "SerialClient.h"

#include <QSerialPort>
#include <QSerialPortInfo>
#include <QThread>

namespace {

QSerialPort::Parity parityFromString(const QString &value)
{
    const QString lower = value.trimmed().toLower();
    if (lower == QStringLiteral("even"))
        return QSerialPort::EvenParity;
    if (lower == QStringLiteral("odd"))
        return QSerialPort::OddParity;
    if (lower == QStringLiteral("space"))
        return QSerialPort::SpaceParity;
    if (lower == QStringLiteral("mark"))
        return QSerialPort::MarkParity;
    return QSerialPort::NoParity;
}

QSerialPort::StopBits stopBitsFromString(const QString &value)
{
    const QString lower = value.trimmed().toLower();
    if (lower == QStringLiteral("1.5") || lower == QStringLiteral("1_5"))
        return QSerialPort::OneAndHalfStop;
    if (lower == QStringLiteral("2"))
        return QSerialPort::TwoStop;
    return QSerialPort::OneStop;
}

QSerialPort::FlowControl flowControlFromString(const QString &value)
{
    const QString lower = value.trimmed().toLower();
    if (lower == QStringLiteral("hardware"))
        return QSerialPort::HardwareControl;
    if (lower == QStringLiteral("software"))
        return QSerialPort::SoftwareControl;
    return QSerialPort::NoFlowControl;
}

QSerialPort::DataBits dataBitsFromInt(int bits)
{
    switch (bits) {
    case 5:
        return QSerialPort::Data5;
    case 6:
        return QSerialPort::Data6;
    case 7:
        return QSerialPort::Data7;
    default:
        return QSerialPort::Data8;
    }
}

} // namespace

SerialClient::SerialClient(QObject *parent)
    : QObject(parent)
    , m_port(new QSerialPort(this))
{
    connect(m_port, &QSerialPort::readyRead, this, &SerialClient::onReadyRead);
}

SerialClient::~SerialClient()
{
    closePort();
}

QString SerialClient::portId() const
{
    return m_portId;
}

void SerialClient::setPortId(const QString &portId)
{
    m_portId = portId;
}

bool SerialClient::isConnected() const
{
    return m_port && m_port->isOpen();
}

QString SerialClient::portName() const
{
    return m_port ? m_port->portName() : QString();
}

bool SerialClient::openPort(const QString &portName, int baudRate, int dataBits, const QString &parity,
                            const QString &stopBits, const QString &flowControl, QString *errorMessage)
{
    if (portName.trimmed().isEmpty()) {
        if (errorMessage)
            *errorMessage = QStringLiteral("请选择串口");
        return false;
    }

    if (m_port->isOpen())
        closePort();

    m_port->setPortName(portName);
    m_port->setBaudRate(baudRate);
    m_port->setDataBits(dataBitsFromInt(dataBits));
    m_port->setParity(parityFromString(parity));
    m_port->setStopBits(stopBitsFromString(stopBits));
    m_port->setFlowControl(flowControlFromString(flowControl));

    if (!m_port->open(QIODevice::ReadWrite)) {
        if (errorMessage)
            *errorMessage = m_port->errorString();
        return false;
    }

    m_receiveBuffer.clear();
    emit connectionChanged(true);
    return true;
}

void SerialClient::closePort()
{
    if (!m_port->isOpen())
        return;

    m_port->close();
    m_receiveBuffer.clear();
    emit connectionChanged(false);
}

bool SerialClient::sendData(const QByteArray &data, QString *errorMessage)
{
    if (!m_port->isOpen()) {
        if (errorMessage)
            *errorMessage = QStringLiteral("串口未打开");
        return false;
    }
    if (data.isEmpty())
        return true;

    m_port->clear(QSerialPort::Output);
    const qint64 written = m_port->write(data);
    if (written < 0) {
        if (errorMessage)
            *errorMessage = m_port->errorString();
        closePort();
        return false;
    }
    if (!m_port->waitForBytesWritten(1000)) {
        if (errorMessage)
            *errorMessage = QStringLiteral("串口发送超时");
        closePort();
        return false;
    }
    m_port->flush();
    if (m_port->error() != QSerialPort::NoError) {
        if (errorMessage)
            *errorMessage = m_port->errorString();
        closePort();
        return false;
    }
    QThread::msleep(10);
    return true;
}

QByteArray SerialClient::takeReceivedBuffer()
{
    const QByteArray data = m_receiveBuffer;
    m_receiveBuffer.clear();
    return data;
}

void SerialClient::onReadyRead()
{
    const QByteArray chunk = m_port->readAll();
    if (chunk.isEmpty())
        return;
    m_receiveBuffer.append(chunk);
    emit dataReceived(chunk);
}
