namespace AVisionPro.Core.Utilities;

public static class AngleConverter
{
    public const double MotorAngleRange = 360.0;
    public const double MotorProtocolScale = 16384.0;

    public static double NormalizeDegrees(double angle)
    {
        var normalized = angle % MotorAngleRange;
        if (normalized < 0.0)
            normalized += MotorAngleRange;
        return normalized;
    }

    public static double MotorTargetDegrees(double degrees) =>
        ProtocolValueToDegrees(DegreesToProtocolValue(degrees));

    public static uint DegreesToProtocolValue(double degrees)
    {
        
        var normalized = NormalizeDegrees(degrees);
        return (uint)Math.Round(normalized * MotorProtocolScale / MotorAngleRange);
    }

    public static double ProtocolValueToDegrees(uint value) =>
        value * MotorAngleRange / MotorProtocolScale;

    public static double ParseDegrees(string text, out bool ok)
    {
        ok = double.TryParse(text.Trim(), out var value);
        return value;
    }

    public static string FormatDegrees(double degrees, int precision = 3) =>
        degrees.ToString($"F{precision}");

    public static int EstimateMoveDurationMs(double angleDegrees, double speedPercent)
    {
        var speed = Math.Max(speedPercent, 1.0);
        const double fullRotationMs = 30000.0;
        var ms = (int)(Math.Abs(angleDegrees) / MotorAngleRange * fullRotationMs * 100.0 / speed);
        return Math.Max(300, ms);
    }
}
