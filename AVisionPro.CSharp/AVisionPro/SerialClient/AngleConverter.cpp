#include "AngleConverter.h"

#include <QtGlobal>
#include <QtMath>
#include <cmath>

const double AngleConverter::kMotorAngleRange = 360.0;
const double AngleConverter::kMotorProtocolScale = 16384.0;

double AngleConverter::normalizeDegrees(double angle)
{
    double normalized = std::fmod(angle, kMotorAngleRange);
    if (normalized < 0.0)
        normalized += kMotorAngleRange;
    return normalized;
}

double AngleConverter::motorTargetDegrees(double degrees)
{
    return protocolValueToDegrees(degreesToProtocolValue(degrees));
}

quint32 AngleConverter::degreesToProtocolValue(double degrees)
{
    const double normalized = normalizeDegrees(degrees);
    return static_cast<quint32>(qRound(normalized * kMotorProtocolScale / kMotorAngleRange));
}

double AngleConverter::protocolValueToDegrees(quint32 value)
{
    return static_cast<double>(value) * kMotorAngleRange / kMotorProtocolScale;
}

double AngleConverter::parseDegrees(const QString &text, bool *ok)
{
    bool localOk = false;
    const double value = text.trimmed().toDouble(&localOk);
    if (ok)
        *ok = localOk;
    return value;
}

double AngleConverter::convertDegrees(double inputDegrees, double offset, double scale, bool normalize,
                                    bool clampEnabled, double clampMin, double clampMax, bool *ok)
{
    if (ok)
        *ok = true;

    double result = inputDegrees * scale + offset;
    if (normalize)
        result = normalizeDegrees(result);
    if (clampEnabled)
        result = qBound(clampMin, result, clampMax);
    return result;
}

QString AngleConverter::formatDegrees(double degrees, int precision)
{
    return QString::number(degrees, 'f', precision);
}

int AngleConverter::estimateMoveDurationMs(double angleDegrees, double speedPercent)
{
    const double speed = qMax(speedPercent, 1.0);
    const double fullRotationMs = 30000.0;
    const int ms = static_cast<int>(qAbs(angleDegrees) / kMotorAngleRange * fullRotationMs * 100.0 / speed);
    return qMax(300, ms);
}
