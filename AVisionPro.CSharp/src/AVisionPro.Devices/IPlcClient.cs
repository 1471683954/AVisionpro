using AVisionPro.Core.Models;

namespace AVisionPro.Devices;

public interface IPlcClient
{
    bool IsConnected { get; }
    bool ReadVariable(PlcVariableEntry entry, out string value, out string? errorMessage);
    bool WriteVariable(PlcVariableEntry entry, string value, out string? errorMessage);
}
