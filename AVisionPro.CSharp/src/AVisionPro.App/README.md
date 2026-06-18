# AVisionPro.App (Avalonia)

基于 **.NET 8** + **Avalonia 11** 的新版桌面壳（与 Qt 版 `AVisionPro` 并行开发）。

## 环境要求

- .NET SDK 8.0+（已安装到 `~/.dotnet`）
- Kylin / Linux x64 图形环境（X11 或 Wayland）

## 一次性配置

```bash
source ../scripts/setup-dotnet-env.sh
# 或把 DOTNET_ROOT / PATH 写入 ~/.bashrc（见 scripts/install-dotnet.sh 输出）
dotnet new install Avalonia.Templates
```

> 注意：NuGet 上最新 Avalonia 模板可能默认 `net10.0`。在仅安装 .NET 8 SDK 的机器上，请像本仓库一样将 `TargetFramework` 改为 `net8.0`，Avalonia 包用 `11.2.x`。

## 编译与运行

```bash
source ../scripts/setup-dotnet-env.sh
cd AVisionPro.App
dotnet build -c Release
dotnet run -c Release
```

## 编辑器

- **Cursor / VS Code**：安装扩展 **C# Dev Kit** 或 **C#**
- **JetBrains Rider**（Linux 版）：打开 `AVisionPro.App.csproj`

Linux 无法安装 Visual Studio（完整版）；请使用 VS Code 或 Rider。
