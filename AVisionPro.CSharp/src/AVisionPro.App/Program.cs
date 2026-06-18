using Avalonia;
using System;
using AVisionPro.Scripting;

namespace AVisionPro.App;

sealed class Program
{
    [STAThread]
    public static void Main(string[] args)
    {
        FlowScriptPaths.DeployContractAssembly();
        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }

    // Avalonia configuration, don't remove; also used by visual designer.
    public static AppBuilder BuildAvaloniaApp()
        => AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .WithInterFont()
            .LogToTrace();
}
