#ifndef ANGLECONVERTER_H
#define ANGLECONVERTER_H

#include <QString>
#include <QtGlobal>

class AngleConverter
{
public:
    static const double kMotorAngleRange;
    static const double kMotorProtocolScale;

    /** 将角度归一化到 [0, 360) */
    static double normalizeDegrees(double angle);

    /** 与电机协议对齐的目标角（归一化 + 按协议精度量化） */
    static double motorTargetDegrees(double degrees);

    /** 角度(°) → 电机协议 4 字节（无符号绝对角 0~360°，与 AVision 一致） */
    static quint32 degreesToProtocolValue(double degrees);

    /** 电机协议整型值 → 角度(°) */
    static double protocolValueToDegrees(quint32 value);

    /** 解析字符串为角度，失败时 ok=false */
    static double parseDegrees(const QString &text, bool *ok = nullptr);

    /**
     * 转角度：output = input * scale + offset，可选归一化与限幅。
     * clampEnabled 为 true 时，结果限制在 [clampMin, clampMax]。
     */
    static double convertDegrees(double inputDegrees, double offset, double scale, bool normalize,
                                bool clampEnabled, double clampMin, double clampMax, bool *ok = nullptr);

    static QString formatDegrees(double degrees, int precision = 2);

    /** 按角度与速度(0~100%)估算电机转动耗时(ms) */
    static int estimateMoveDurationMs(double angleDegrees, double speedPercent);
};

#endif // ANGLECONVERTER_H
