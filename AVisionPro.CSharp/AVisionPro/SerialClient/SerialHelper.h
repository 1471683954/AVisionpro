#ifndef SERIALHELPER_H
#define SERIALHELPER_H

#include <QByteArray>
#include <QString>

class SerialHelper
{
public:
    static quint16 crc16(const unsigned char *buf, int len);
    static QByteArray hexStringToByteArray(const QString &hexStr);

    /** 按协议组帧：速度 (0~100%)，角度为绝对位置 0~360°（无符号），返回 16 字节数据帧 */
    static QByteArray buildMotorFrame(float speed, double angle);
    static QString formatFrameHex(const QByteArray &frame);

    /** 通过指定串口发送电机指令，成功返回 true */
    static bool sendMotorCommand(const QString &portId, float speed, double angle,
                                 QString *errorMessage = nullptr, QString *frameHex = nullptr);
};

#endif // SERIALHELPER_H
