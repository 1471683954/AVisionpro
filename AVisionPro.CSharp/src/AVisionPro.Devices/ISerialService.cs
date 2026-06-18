using AVisionPro.Core.Settings;

namespace AVisionPro.Devices;

public interface ISerialService : ISerialMotorBackend
{
    double MotorCurrentAngle(string portId);
    void SetMotorCurrentAngle(string portId, double degrees);
}
