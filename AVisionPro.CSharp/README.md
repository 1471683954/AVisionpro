# AVisionPro.CSharp

AVisionPro 的 **C# / .NET 8 / Avalonia** 版本，与 Qt 版 **并行开发**，共用同一套配置文件。

## 解决方案结构

```
AVisionPro.CSharp/
├── AVisionPro.sln
└── src/
    ├── AVisionPro.App/      Avalonia 桌面 UI
    ├── AVisionPro.Core/   配置、流程 JSON、与 Qt 兼容的 FlowStore
    └── AVisionPro.Flow/   流程执行引擎（FlowEngine，逐步移植 FlowRunner）
```

## 环境

```bash
source ../scripts/setup-dotnet-env.sh   # 或 ~/.bashrc 中的 DOTNET_ROOT
dotnet build AVisionPro.sln -c Release
dotnet run --project src/AVisionPro.App/AVisionPro.App.csproj -c Release
```

## 与 Qt 版关系

| 项目 | 路径 | 说明 |
|------|------|------|
| Qt 版（现有） | `../AVisionPro/` | 继续可用 |
| C# 版（新） | `AVisionPro.CSharp/` | 本仓库 |

配置路径：`~/.config/AVisionPro/AVisionPro.ini`（与 Qt `QSettings` 一致）

## 后续计划

1. 移植 FlowRunner 节点执行
2. PLC / 视觉 / 串口设备层
3. 流程编辑器 UI
4. 表达式节点
