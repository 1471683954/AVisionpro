using AVisionPro.Core.Settings;

namespace AVisionPro.Devices.Serial;

public sealed class SerialService : ISerialService
{
    private static readonly Lazy<SerialService> InstanceLazy = new(() => new SerialService());
    public static SerialService Instance => InstanceLazy.Value;

    private readonly AppSettings _settings;

    public SerialService(AppSettings? settings = null)
    {
        _settings = settings ?? AppSettings.Instance;
    }

    public double MotorCurrentAngle(string portId) => _settings.MotorCurrentAngle(portId);

    public void SetMotorCurrentAngle(string portId, double degrees) =>
        _settings.SetMotorCurrentAngle(portId, degrees);

    public bool SendMotorRelativeMove(string portId, float speedPercent, double frameAngleDegrees, out string? errorMessage) =>
        SerialHelper.SendMotorCommand(portId, speedPercent, frameAngleDegrees, out errorMessage, out _);
}
