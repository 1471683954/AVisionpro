using AVisionPro.Auth;
using AVisionPro.Core.Settings;
using AVisionPro.Devices;
using AVisionPro.Flow;

namespace AVisionPro.App;

public sealed class AppServices
{
    private static readonly Lazy<AppServices> InstanceLazy = new(() => new AppServices());
    public static AppServices Instance => InstanceLazy.Value;

    private AppServices()
    {
        Settings = AppSettings.Instance;
        Auth = AuthManager.Instance;
    }

    public AppSettings Settings { get; }
    public AuthManager Auth { get; }
    public PlcClient Plc { get; private set; } = null!;
    public VisionClientManager Vision { get; private set; } = null!;
    public SerialService Serial { get; private set; } = null!;
    public FlowRunnerManager FlowRunner { get; private set; } = FlowRunnerManager.Instance;

    public void Initialize()
    {
        Plc = new PlcClient(Settings);
        Vision = new VisionClientManager(Settings);
        Serial = new SerialService(Settings);
        Settings.SetSerialBackend(Serial);

        FlowRunner.Configure(new FlowRunnerServices
        {
            Plc = Plc,
            Vision = Vision,
            Serial = Serial,
        });

        Auth.Login("admin", "123456", out _);

        Vision.ConnectEnabledServers();
        if (Settings.PlcConnectionEnabled)
            Plc.Connect(out _);
        Serial.ConnectEnabledPorts();
    }
}
