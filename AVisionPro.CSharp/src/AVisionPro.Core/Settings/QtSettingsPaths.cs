namespace AVisionPro.Core.Settings;

/// <summary>
/// 配置文件路径：Linux 与 Qt QSettings IniFormat 一致（~/.config/AVisionPro/）；
/// Windows 使用 %AppData%/AVisionPro/，与同目录下的 scripting 缓存一致。
/// </summary>
public static class QtSettingsPaths
{
    public const string Organization = "AVisionPro";
    public const string Application = "AVisionPro";

    public static string ConfigFilePath()
    {
        if (OperatingSystem.IsWindows())
        {
            var appData = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                Organization,
                $"{Application}.ini");
            var legacy = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
                ".config",
                Organization,
                $"{Application}.ini");
            if (!File.Exists(appData) && File.Exists(legacy))
                return legacy;
            return appData;
        }

        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        return Path.Combine(home, ".config", Organization, $"{Application}.ini");
    }
}
