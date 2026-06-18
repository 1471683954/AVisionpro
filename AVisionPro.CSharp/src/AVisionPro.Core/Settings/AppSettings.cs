using AVisionPro.Core.Models;
using AVisionPro.Core.Settings;
using AVisionPro.Core.Utilities;

namespace AVisionPro.Core.Settings;

/// <summary>读取 Qt QSettings INI 配置，供流程引擎与设备层使用。</summary>
public sealed class AppSettings
{
    private static readonly Lazy<AppSettings> InstanceLazy = new(() => new AppSettings());
    public static AppSettings Instance => InstanceLazy.Value;

    private readonly QtIniSettings _ini = new();
    private ISerialMotorBackend? _serialBackend;

    private List<PlcVariableEntry> _plcVariables = [];
    private List<PlcFlowTriggerEntry> _plcFlowTriggers = [];
    private List<VisionServerEntry> _visionServers = [];
    private List<GlobalVariableGroup> _globalVariableGroups = [];
    private List<GlobalVariableEntry> _globalVariables = [];
    private List<SerialPortEntry> _serialPorts = [];

    private string _plcIp = "192.168.0.1";
    private int _plcRack = 0;
    private int _plcSlot = 1;
    private int _plcDbNumber = 1;
    private int _plcPollIntervalMs = 100;
    private bool _plcConnectionEnabled;
    private int _layoutRows = 1;
    private int _layoutCols = 1;

    private AppSettings() => Load();

    public string PlcIp => _plcIp;
    public int PlcRack => _plcRack;
    public int PlcSlot => _plcSlot;
    public int PlcDbNumber => _plcDbNumber;
    public int PlcPollIntervalMs => _plcPollIntervalMs;
    public bool PlcConnectionEnabled => _plcConnectionEnabled;
    public int LayoutRows => _layoutRows;
    public int LayoutCols => _layoutCols;

    public void SetSerialBackend(ISerialMotorBackend backend) => _serialBackend = backend;

    public IReadOnlyList<PlcVariableEntry> PlcVariables => _plcVariables;
    public IReadOnlyList<PlcFlowTriggerEntry> PlcFlowTriggers => _plcFlowTriggers;
    public IReadOnlyList<VisionServerEntry> VisionServers => _visionServers;
    public IReadOnlyList<GlobalVariableGroup> GlobalVariableGroups => _globalVariableGroups;
    public IReadOnlyList<GlobalVariableEntry> GlobalVariables => _globalVariables;
    public IReadOnlyList<SerialPortEntry> SerialPorts => _serialPorts;

    public void Load()
    {
        if (!_ini.Exists)
            return;

        _ini.Reload();
        LoadPlcConnection();
        LoadPlcVariables();
        LoadPlcFlowTriggers();
        LoadVisionServers();
        LoadGlobalVariableGroups();
        LoadGlobalVariables();
        EnsureDefaultGlobalVariableGroup();
        LoadSerialPorts();
        LoadLayout();
    }

    public void SetPlcConnection(string ip, int rack, int slot, int dbNumber, int pollIntervalMs, bool connectionEnabled)
    {
        _plcIp = ip.Trim();
        _plcRack = rack;
        _plcSlot = slot;
        _plcDbNumber = dbNumber;
        _plcPollIntervalMs = pollIntervalMs;
        _plcConnectionEnabled = connectionEnabled;
    }

    public void SetLayoutGrid(int rows, int cols)
    {
        if (!LayoutGridHelper.IsValid(rows, cols))
        {
            rows = 1;
            cols = 1;
        }

        _layoutRows = rows;
        _layoutCols = cols;
    }

    public void SetVisionServers(IReadOnlyList<VisionServerEntry> servers) =>
        _visionServers = servers.Select(CloneVisionServer).ToList();

    public void SetSerialPorts(IReadOnlyList<SerialPortEntry> ports) =>
        _serialPorts = ports.Select(CloneSerialPort).ToList();

    public void SetPlcVariables(IReadOnlyList<PlcVariableEntry> variables) =>
        _plcVariables = variables.Select(ClonePlcVariable).ToList();

    public void SetPlcFlowTriggers(IReadOnlyList<PlcFlowTriggerEntry> triggers) =>
        _plcFlowTriggers = triggers.Select(ClonePlcFlowTrigger).ToList();

    public void SetGlobalVariableGroups(IReadOnlyList<GlobalVariableGroup> groups) =>
        _globalVariableGroups = groups.Select(CloneGlobalVariableGroup).ToList();

    public void SetGlobalVariables(IReadOnlyList<GlobalVariableEntry> variables) =>
        _globalVariables = variables.Select(CloneGlobalVariable).ToList();

    public void SavePlcConnection()
    {
        _ini.Reload();
        _ini.SetValue("PLC", "ip", _plcIp);
        _ini.SetValue("PLC", "rack", _plcRack.ToString());
        _ini.SetValue("PLC", "slot", _plcSlot.ToString());
        _ini.SetValue("PLC", "dbNumber", _plcDbNumber.ToString());
        _ini.SetValue("PLC", "pollIntervalMs", _plcPollIntervalMs.ToString());
        _ini.SetValue("PLC", "connectionEnabled", _plcConnectionEnabled.ToString().ToLowerInvariant());
        _ini.Save();
    }

    public void SavePlcVariables()
    {
        _ini.Reload();
        _ini.SetValue("PlcVariables", "count", _plcVariables.Count.ToString());
        for (var i = 0; i < _plcVariables.Count; i++)
        {
            var entry = _plcVariables[i];
            var prefix = $"var_{i}/";
            _ini.SetValue("PlcVariables", prefix + "id", entry.Id);
            _ini.SetValue("PlcVariables", prefix + "name", entry.Name);
            _ini.SetValue("PlcVariables", prefix + "dbNumber", entry.DbNumber.ToString());
            _ini.SetValue("PlcVariables", prefix + "offset", entry.Offset.ToString());
            _ini.SetValue("PlcVariables", prefix + "byteSize", entry.ByteSize.ToString());
            _ini.SetValue("PlcVariables", prefix + "dataType", PlcVariableEntry.DataTypeDisplayName(entry.DataType));
        }

        _ini.Save();
    }

    public void SavePlcFlowTriggers()
    {
        _ini.Reload();
        _ini.SetValue("PlcFlowTriggers", "count", _plcFlowTriggers.Count.ToString());
        for (var i = 0; i < _plcFlowTriggers.Count; i++)
        {
            var entry = _plcFlowTriggers[i];
            var prefix = $"trigger_{i}/";
            _ini.SetValue("PlcFlowTriggers", prefix + "id", entry.Id);
            _ini.SetValue("PlcFlowTriggers", prefix + "variableId", entry.VariableId);
            _ini.SetValue("PlcFlowTriggers", prefix + "fromValue", entry.FromValue);
            _ini.SetValue("PlcFlowTriggers", prefix + "toValue", entry.ToValue);
            _ini.SetValue("PlcFlowTriggers", prefix + "flowId", entry.FlowId);
            _ini.SetValue("PlcFlowTriggers", prefix + "enabled", entry.Enabled.ToString().ToLowerInvariant());
        }

        _ini.Save();
    }

    public void SaveVisionServers()
    {
        _ini.Reload();
        _ini.SetValue("VisionServers", "count", _visionServers.Count.ToString());
        for (var i = 0; i < _visionServers.Count; i++)
        {
            var entry = _visionServers[i];
            var prefix = $"server_{i}/";
            _ini.SetValue("VisionServers", prefix + "id", entry.Id);
            _ini.SetValue("VisionServers", prefix + "name", entry.Name);
            _ini.SetValue("VisionServers", prefix + "host", entry.Host);
            _ini.SetValue("VisionServers", prefix + "port", entry.Port.ToString());
            _ini.SetValue("VisionServers", prefix + "autoReconnect", entry.AutoReconnect.ToString().ToLowerInvariant());
            _ini.SetValue("VisionServers", prefix + "connectionEnabled", entry.ConnectionEnabled.ToString().ToLowerInvariant());
        }

        _ini.Save();
    }

    public void SaveSerialPorts()
    {
        _ini.Reload();
        _ini.SetValue("SerialPorts", "count", _serialPorts.Count.ToString());
        for (var i = 0; i < _serialPorts.Count; i++)
        {
            var entry = _serialPorts[i];
            var prefix = $"port_{i}/";
            _ini.SetValue("SerialPorts", prefix + "id", entry.Id);
            _ini.SetValue("SerialPorts", prefix + "name", entry.Name);
            _ini.SetValue("SerialPorts", prefix + "portName", entry.PortName);
            _ini.SetValue("SerialPorts", prefix + "baudRate", entry.BaudRate.ToString());
            _ini.SetValue("SerialPorts", prefix + "dataBits", entry.DataBits.ToString());
            _ini.SetValue("SerialPorts", prefix + "parity", entry.Parity);
            _ini.SetValue("SerialPorts", prefix + "stopBits", entry.StopBits);
            _ini.SetValue("SerialPorts", prefix + "flowControl", entry.FlowControl);
            _ini.SetValue("SerialPorts", prefix + "connectionEnabled", entry.ConnectionEnabled.ToString().ToLowerInvariant());
            _ini.SetValue("SerialPorts", prefix + "currentAngle", entry.CurrentAngle.ToString("G"));
        }

        _ini.Save();
    }

    public void SaveGlobalVariables()
    {
        _ini.Reload();
        _ini.SetValue("GlobalVariableGroups", "count", _globalVariableGroups.Count.ToString());
        for (var i = 0; i < _globalVariableGroups.Count; i++)
        {
            var group = _globalVariableGroups[i];
            var groupPrefix = $"group_{i}/";
            _ini.SetValue("GlobalVariableGroups", groupPrefix + "id", group.Id);
            _ini.SetValue("GlobalVariableGroups", groupPrefix + "name", group.Name);
        }

        _ini.SetValue("GlobalVariables", "count", _globalVariables.Count.ToString());
        for (var i = 0; i < _globalVariables.Count; i++)
        {
            var entry = _globalVariables[i];
            var prefix = $"var_{i}/";
            _ini.SetValue("GlobalVariables", prefix + "id", entry.Id);
            _ini.SetValue("GlobalVariables", prefix + "groupId", entry.GroupId);
            _ini.SetValue("GlobalVariables", prefix + "name", entry.Name);
            _ini.SetValue("GlobalVariables", prefix + "dataType", entry.DataType.ToString());
            _ini.SetValue("GlobalVariables", prefix + "value", entry.Value);
            _ini.SetValue("GlobalVariables", prefix + "description", entry.Description);
        }

        _ini.Save();
    }

    public void SaveLayout()
    {
        _ini.Reload();
        _ini.SetValue("System", "layoutRows", _layoutRows.ToString());
        _ini.SetValue("System", "layoutCols", _layoutCols.ToString());
        _ini.Save();
    }

    public PlcVariableEntry? FindPlcVariable(string variableId) =>
        _plcVariables.FirstOrDefault(v => v.Id == variableId);

    public VisionServerEntry? ServerById(string serverId) =>
        _visionServers.FirstOrDefault(s => s.Id == serverId);

    public GlobalVariableGroup? GlobalVariableGroupById(string id) =>
        _globalVariableGroups.FirstOrDefault(g => g.Id == id);

    public GlobalVariableEntry? GlobalVariableById(string id) =>
        _globalVariables.FirstOrDefault(v => v.Id == id);

    public SerialPortEntry? SerialPortById(string portId) =>
        _serialPorts.FirstOrDefault(p => p.Id == portId);

    public double MotorCurrentAngle(string portId) =>
        SerialPortById(portId)?.CurrentAngle ?? 0.0;

    public void SetMotorCurrentAngle(string portId, double degrees)
    {
        var entry = _serialPorts.FirstOrDefault(p => p.Id == portId);
        if (entry != null)
            entry.CurrentAngle = degrees;
    }

    public bool MoveMotorToTarget(string portId, float speedPercent, double targetDegrees, out string? errorMessage)
    {
        errorMessage = null;
        var current = MotorCurrentAngle(portId);
        var target = AngleConverter.MotorTargetDegrees(targetDegrees);
        if (!SendMotorRelativeMove(portId, speedPercent, target, out errorMessage))
            return false;

        var moveDelta = Math.Abs(target - current);
        if (moveDelta > AngleConverter.MotorAngleRange / 2.0)
            moveDelta = AngleConverter.MotorAngleRange - moveDelta;

        var waitMs = AngleConverter.EstimateMoveDurationMs(moveDelta, speedPercent);
        if (waitMs > 0)
            Thread.Sleep(waitMs);

        SetMotorCurrentAngle(portId, target);
        return true;
    }

    public bool MoveMotorHome(string portId, float speedPercent, double homingDeltaDegrees, out string? errorMessage)
    {
        errorMessage = null;
        var current = MotorCurrentAngle(portId);
        var homingTarget = AngleConverter.MotorTargetDegrees(homingDeltaDegrees);
        if (!SendMotorRelativeMove(portId, speedPercent, homingTarget, out errorMessage))
            return false;

        var moveDelta = Math.Abs(homingTarget - current);
        if (moveDelta > AngleConverter.MotorAngleRange / 2.0)
            moveDelta = AngleConverter.MotorAngleRange - moveDelta;

        var waitMs = AngleConverter.EstimateMoveDurationMs(moveDelta, speedPercent);
        if (waitMs > 0)
            Thread.Sleep(waitMs);

        SetMotorCurrentAngle(portId, 0.0);
        return true;
    }

    private bool SendMotorRelativeMove(string portId, float speedPercent, double frameAngleDegrees, out string? errorMessage)
    {
        if (_serialBackend != null)
            return _serialBackend.SendMotorRelativeMove(portId, speedPercent, frameAngleDegrees, out errorMessage);

        errorMessage = "串口服务未配置";
        return false;
    }

    private void LoadPlcConnection()
    {
        _plcIp = _ini.GetValue("PLC", "ip") ?? _plcIp;
        _plcRack = ParseInt(_ini.GetValue("PLC", "rack"), _plcRack);
        _plcSlot = ParseInt(_ini.GetValue("PLC", "slot"), _plcSlot);
        _plcDbNumber = ParseInt(_ini.GetValue("PLC", "dbNumber"), _plcDbNumber);
        _plcPollIntervalMs = ParseInt(_ini.GetValue("PLC", "pollIntervalMs"), _plcPollIntervalMs);
        _plcConnectionEnabled = ParseBool(_ini.GetValue("PLC", "connectionEnabled"), _plcConnectionEnabled);
    }

    private void LoadLayout()
    {
        _layoutRows = ParseInt(_ini.GetValue("System", "layoutRows"), _layoutRows);
        _layoutCols = ParseInt(_ini.GetValue("System", "layoutCols"), _layoutCols);
        if (!LayoutGridHelper.IsValid(_layoutRows, _layoutCols))
        {
            _layoutRows = 1;
            _layoutCols = 1;
        }
    }

    private void LoadPlcVariables()
    {
        _plcVariables = [];
        var countText = _ini.GetValue("PlcVariables", "count");
        if (!int.TryParse(countText, out var count) || count <= 0)
            return;

        for (var i = 0; i < count; i++)
        {
            var prefix = $"var_{i}/";
            var entry = new PlcVariableEntry
            {
                Id = _ini.GetValue("PlcVariables", prefix + "id") ?? string.Empty,
                Name = _ini.GetValue("PlcVariables", prefix + "name") ?? string.Empty,
                DbNumber = ParseInt(_ini.GetValue("PlcVariables", prefix + "dbNumber"), 1),
                Offset = ParseInt(_ini.GetValue("PlcVariables", prefix + "offset"), 0),
                ByteSize = ParseInt(_ini.GetValue("PlcVariables", prefix + "byteSize"), 2),
                DataType = PlcVariableEntry.DataTypeFromString(_ini.GetValue("PlcVariables", prefix + "dataType")),
            };
            if (!string.IsNullOrEmpty(entry.Name))
                _plcVariables.Add(entry);
        }
    }

    private void LoadPlcFlowTriggers()
    {
        _plcFlowTriggers = [];
        var countText = _ini.GetValue("PlcFlowTriggers", "count");
        if (!int.TryParse(countText, out var count) || count <= 0)
            return;

        for (var i = 0; i < count; i++)
        {
            var prefix = $"trigger_{i}/";
            var entry = new PlcFlowTriggerEntry
            {
                Id = _ini.GetValue("PlcFlowTriggers", prefix + "id") ?? string.Empty,
                VariableId = _ini.GetValue("PlcFlowTriggers", prefix + "variableId") ?? string.Empty,
                FromValue = _ini.GetValue("PlcFlowTriggers", prefix + "fromValue") ?? "0",
                ToValue = _ini.GetValue("PlcFlowTriggers", prefix + "toValue") ?? "1",
                FlowId = _ini.GetValue("PlcFlowTriggers", prefix + "flowId") ?? string.Empty,
                Enabled = ParseBool(_ini.GetValue("PlcFlowTriggers", prefix + "enabled"), true),
            };
            if (string.IsNullOrEmpty(entry.Id))
                entry.Id = Guid.NewGuid().ToString("N");
            if (!string.IsNullOrEmpty(entry.VariableId) && !string.IsNullOrEmpty(entry.FlowId))
                _plcFlowTriggers.Add(entry);
        }
    }

    private void LoadVisionServers()
    {
        _visionServers = [];
        var countText = _ini.GetValue("VisionServers", "count");
        if (!int.TryParse(countText, out var count) || count <= 0)
        {
            _visionServers.Add(new VisionServerEntry
            {
                Id = Guid.NewGuid().ToString("N"),
                Name = "默认服务器",
            });
            return;
        }

        for (var i = 0; i < count; i++)
        {
            var prefix = $"server_{i}/";
            var entry = new VisionServerEntry
            {
                Id = _ini.GetValue("VisionServers", prefix + "id") ?? string.Empty,
                Name = _ini.GetValue("VisionServers", prefix + "name") ?? string.Empty,
                Host = _ini.GetValue("VisionServers", prefix + "host") ?? "127.0.0.1",
                Port = (ushort)ParseInt(_ini.GetValue("VisionServers", prefix + "port"), 8888),
                AutoReconnect = ParseBool(_ini.GetValue("VisionServers", prefix + "autoReconnect"), true),
                ConnectionEnabled = ParseBool(_ini.GetValue("VisionServers", prefix + "connectionEnabled"), false),
            };
            if (!string.IsNullOrEmpty(entry.Name) && !string.IsNullOrEmpty(entry.Host))
                _visionServers.Add(entry);
        }

        if (_visionServers.Count == 0)
            _visionServers.Add(new VisionServerEntry
            {
                Id = Guid.NewGuid().ToString("N"),
                Name = "默认服务器",
            });
    }

    private void LoadGlobalVariableGroups()
    {
        _globalVariableGroups = [];
        var countText = _ini.GetValue("GlobalVariableGroups", "count");
        if (!int.TryParse(countText, out var count) || count <= 0)
            return;

        for (var i = 0; i < count; i++)
        {
            var prefix = $"group_{i}/";
            var group = new GlobalVariableGroup
            {
                Id = _ini.GetValue("GlobalVariableGroups", prefix + "id") ?? string.Empty,
                Name = _ini.GetValue("GlobalVariableGroups", prefix + "name") ?? string.Empty,
            };
            if (string.IsNullOrEmpty(group.Id))
                group.Id = GlobalVariableGroup.CreateNew(group.Name).Id;
            if (!string.IsNullOrEmpty(group.Name))
                _globalVariableGroups.Add(group);
        }
    }

    private void EnsureDefaultGlobalVariableGroup()
    {
        if (_globalVariableGroups.Count > 0)
            return;

        _globalVariableGroups.Add(GlobalVariableGroup.CreateDefault());
    }

    private void LoadGlobalVariables()
    {
        _globalVariables = [];
        var countText = _ini.GetValue("GlobalVariables", "count");
        if (!int.TryParse(countText, out var count) || count <= 0)
            return;

        for (var i = 0; i < count; i++)
        {
            var prefix = $"var_{i}/";
            var dataType = GlobalVariableValidation.TypeFromString(_ini.GetValue("GlobalVariables", prefix + "dataType"));
            var entry = new GlobalVariableEntry
            {
                Id = _ini.GetValue("GlobalVariables", prefix + "id") ?? string.Empty,
                GroupId = _ini.GetValue("GlobalVariables", prefix + "groupId") ?? string.Empty,
                Name = _ini.GetValue("GlobalVariables", prefix + "name") ?? string.Empty,
                DataType = dataType,
                Value = _ini.GetValue("GlobalVariables", prefix + "value")
                        ?? (dataType == GlobalVariableType.Bool ? "false" : "0"),
                Description = _ini.GetValue("GlobalVariables", prefix + "description") ?? string.Empty,
            };
            if (!string.IsNullOrEmpty(entry.Name) && !string.IsNullOrEmpty(entry.GroupId))
                _globalVariables.Add(entry);
        }
    }

    private void LoadSerialPorts()
    {
        _serialPorts = [];
        var countText = _ini.GetValue("SerialPorts", "count");
        if (!int.TryParse(countText, out var count) || count <= 0)
        {
            _serialPorts.Add(new SerialPortEntry
            {
                Id = Guid.NewGuid().ToString("N"),
                Name = "串口1",
            });
            return;
        }

        for (var i = 0; i < count; i++)
        {
            var prefix = $"port_{i}/";
            var entry = new SerialPortEntry
            {
                Id = _ini.GetValue("SerialPorts", prefix + "id") ?? string.Empty,
                Name = _ini.GetValue("SerialPorts", prefix + "name") ?? string.Empty,
                PortName = _ini.GetValue("SerialPorts", prefix + "portName") ?? string.Empty,
                BaudRate = ParseInt(_ini.GetValue("SerialPorts", prefix + "baudRate"), 9600),
                DataBits = ParseInt(_ini.GetValue("SerialPorts", prefix + "dataBits"), 8),
                Parity = _ini.GetValue("SerialPorts", prefix + "parity") ?? "none",
                StopBits = _ini.GetValue("SerialPorts", prefix + "stopBits") ?? "1",
                FlowControl = _ini.GetValue("SerialPorts", prefix + "flowControl") ?? "none",
                ConnectionEnabled = ParseBool(_ini.GetValue("SerialPorts", prefix + "connectionEnabled"), false),
                CurrentAngle = ParseDouble(_ini.GetValue("SerialPorts", prefix + "currentAngle"), 0.0),
            };
            if (!string.IsNullOrEmpty(entry.Name) && !string.IsNullOrEmpty(entry.PortName))
                _serialPorts.Add(entry);
        }

        if (_serialPorts.Count == 0)
        {
            _serialPorts.Add(new SerialPortEntry
            {
                Id = Guid.NewGuid().ToString("N"),
                Name = "串口1",
            });
        }
    }

    private static int ParseInt(string? text, int defaultValue) =>
        int.TryParse(text, out var value) ? value : defaultValue;

    private static double ParseDouble(string? text, double defaultValue) =>
        double.TryParse(text, out var value) ? value : defaultValue;

    private static bool ParseBool(string? text, bool defaultValue) =>
        bool.TryParse(text, out var value) ? value : defaultValue;

    private static VisionServerEntry CloneVisionServer(VisionServerEntry entry) => new()
    {
        Id = entry.Id,
        Name = entry.Name,
        Host = entry.Host,
        Port = entry.Port,
        AutoReconnect = entry.AutoReconnect,
        ConnectionEnabled = entry.ConnectionEnabled,
    };

    private static SerialPortEntry CloneSerialPort(SerialPortEntry entry) => new()
    {
        Id = entry.Id,
        Name = entry.Name,
        PortName = entry.PortName,
        BaudRate = entry.BaudRate,
        DataBits = entry.DataBits,
        Parity = entry.Parity,
        StopBits = entry.StopBits,
        FlowControl = entry.FlowControl,
        ConnectionEnabled = entry.ConnectionEnabled,
        CurrentAngle = entry.CurrentAngle,
    };

    private static GlobalVariableGroup CloneGlobalVariableGroup(GlobalVariableGroup group) => new()
    {
        Id = group.Id,
        Name = group.Name,
    };

    private static GlobalVariableEntry CloneGlobalVariable(GlobalVariableEntry entry) => new()
    {
        Id = entry.Id,
        GroupId = entry.GroupId,
        Name = entry.Name,
        DataType = entry.DataType,
        Value = entry.Value,
        Description = entry.Description,
    };

    private static PlcVariableEntry ClonePlcVariable(PlcVariableEntry entry) => new()
    {
        Id = entry.Id,
        Name = entry.Name,
        DbNumber = entry.DbNumber,
        Offset = entry.Offset,
        ByteSize = entry.ByteSize,
        DataType = entry.DataType,
    };

    private static PlcFlowTriggerEntry ClonePlcFlowTrigger(PlcFlowTriggerEntry entry) => new()
    {
        Id = entry.Id,
        VariableId = entry.VariableId,
        FromValue = entry.FromValue,
        ToValue = entry.ToValue,
        FlowId = entry.FlowId,
        Enabled = entry.Enabled,
    };
}

public static class LayoutGridHelper
{
    public static bool IsValid(int rows, int cols) => rows >= 1 && cols >= 1;

    public static string DisplayName(int rows, int cols) => $"{rows} 行 × {cols} 列";
}

/// <summary>由 AVisionPro.Devices 实现的串口电机后端。</summary>
public interface ISerialMotorBackend
{
    bool SendMotorRelativeMove(string portId, float speedPercent, double frameAngleDegrees, out string? errorMessage);
}
