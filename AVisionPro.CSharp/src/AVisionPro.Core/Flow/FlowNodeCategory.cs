namespace AVisionPro.Core.Flow;

public enum FlowNodeCategory
{
    Control,
    Plc,
    Vision,
    Logic,
    Serial,
}

public static class FlowNodeMetadata
{
    public const double NodeWidth = 176;
    public const double NodeHeight = 76;
    public const double PortRadius = 7;
    public const double PortHitSlop = 12;
    public const double ConnectionTargetSceneSlop = 8;
    public const double ConnectionHitSceneSlop = 8;
    public const double GridSize = 10;

    private static readonly FlowNodeType[] PaletteTypes =
    [
        FlowNodeType.Delay,
        FlowNodeType.Branch,
        FlowNodeType.ReadPlc,
        FlowNodeType.WritePlc,
        FlowNodeType.ReadImage,
        FlowNodeType.VisionProcess,
        FlowNodeType.DisplayView,
        FlowNodeType.ReadVisionVar,
        FlowNodeType.WriteVisionVar,
        FlowNodeType.ConvertAngle,
        FlowNodeType.HomeAngle,
        FlowNodeType.CSharpScript,
    ];

    public static IReadOnlyList<FlowNodeType> PaletteNodeTypes => PaletteTypes;

    public static FlowNodeCategory GetCategory(FlowNodeType type) => type switch
    {
        FlowNodeType.ReadPlc or FlowNodeType.WritePlc => FlowNodeCategory.Plc,
        FlowNodeType.ReadImage or FlowNodeType.VisionProcess or FlowNodeType.DisplayView
            or FlowNodeType.ReadVisionVar or FlowNodeType.WriteVisionVar or FlowNodeType.SaveImage => FlowNodeCategory.Vision,
        FlowNodeType.Condition or FlowNodeType.Branch or FlowNodeType.CSharpScript => FlowNodeCategory.Logic,
        FlowNodeType.ConvertAngle or FlowNodeType.HomeAngle => FlowNodeCategory.Serial,
        _ => FlowNodeCategory.Control,
    };

    public static string GetCategoryName(FlowNodeCategory category) => category switch
    {
        FlowNodeCategory.Plc => "PLC 通信",
        FlowNodeCategory.Vision => "视觉处理",
        FlowNodeCategory.Logic => "逻辑控制",
        FlowNodeCategory.Serial => "串口通信",
        _ => "流程控制",
    };

    public static string GetIcon(FlowNodeType type) => type switch
    {
        FlowNodeType.ReadPlc => "↓",
        FlowNodeType.WritePlc => "↑",
        FlowNodeType.ReadImage => "📷",
        FlowNodeType.VisionProcess => "⚙",
        FlowNodeType.DisplayView => "🖼",
        FlowNodeType.ReadVisionVar => "R",
        FlowNodeType.WriteVisionVar => "W",
        FlowNodeType.Delay => "⏱",
        FlowNodeType.Condition => "?",
        FlowNodeType.Branch => "⑂",
        FlowNodeType.ConvertAngle => "∠",
        FlowNodeType.HomeAngle => "⌂",
        FlowNodeType.SaveImage => "💾",
        FlowNodeType.CSharpScript => "C#",
        _ => "●",
    };

    public static string GetHint(FlowNodeType type) => type switch
    {
        FlowNodeType.ReadPlc => "读取 PLC 变量",
        FlowNodeType.WritePlc => "写入 PLC 变量",
        FlowNodeType.ReadImage => "读取视觉图像变量",
        FlowNodeType.VisionProcess => "触发视觉方案执行",
        FlowNodeType.DisplayView => "显示 mat 图像到窗口",
        FlowNodeType.ReadVisionVar => "读取视觉输出变量",
        FlowNodeType.WriteVisionVar => "写入视觉输入变量",
        FlowNodeType.Delay => "等待指定毫秒",
        FlowNodeType.Condition => "条件分支判断",
        FlowNodeType.Branch => "按 PLC 或视觉变量条件分支（支持 bool）",
        FlowNodeType.ConvertAngle => "发送绝对目标角，并更新串口当前角度",
        FlowNodeType.HomeAngle => "按输入角度转动后将当前角度归零",
        FlowNodeType.SaveImage => "读取 mat 图像并按拼接路径保存",
        FlowNodeType.CSharpScript => "执行自定义 C# 脚本（编译为 DLL 后运行）",
        _ => "流程模块",
    };

    public static string GetAccentColor(FlowNodeCategory category) => category switch
    {
        FlowNodeCategory.Plc => "#1a6bb5",
        FlowNodeCategory.Vision => "#7b52ab",
        FlowNodeCategory.Logic => "#c9922a",
        FlowNodeCategory.Serial => "#3a8a7a",
        _ => "#2a9d6e",
    };

    public static string GetTypeColor(FlowNodeType type) => type switch
    {
        FlowNodeType.ReadPlc or FlowNodeType.WritePlc => "#2d6a9f",
        FlowNodeType.ReadImage or FlowNodeType.VisionProcess or FlowNodeType.ReadVisionVar
            or FlowNodeType.WriteVisionVar => "#6a4fa0",
        FlowNodeType.Condition or FlowNodeType.Branch or FlowNodeType.CSharpScript => "#b8860b",
        FlowNodeType.ConvertAngle or FlowNodeType.HomeAngle => "#2f8f78",
        FlowNodeType.SaveImage => "#5a7a9a",
        FlowNodeType.DisplayView => "#c06030",
        FlowNodeType.Delay => "#4a6078",
        _ => "#3d5a73",
    };

    public static bool IsLegacyType(FlowNodeType type) =>
        type is FlowNodeType.Start or FlowNodeType.End or FlowNodeType.Condition;

    public static IEnumerable<(FlowNodeCategory Category, IReadOnlyList<FlowNodeType> Types)> GetPaletteGroups()
    {
        return Enum.GetValues<FlowNodeCategory>()
            .Select(category => (
                category,
                (IReadOnlyList<FlowNodeType>)PaletteTypes.Where(t => GetCategory(t) == category).ToList()))
            .Where(group => group.Item2.Count > 0);
    }
}

public enum FlowNodeRunState
{
    Idle,
    Running,
    Success,
    Error,
}

public static class FlowNodeRunStateNames
{
    public static string GetName(FlowNodeRunState state) => state switch
    {
        FlowNodeRunState.Running => "运行中",
        FlowNodeRunState.Success => "成功",
        FlowNodeRunState.Error => "失败",
        _ => "未运行",
    };

    public static string GetColor(FlowNodeRunState state) => state switch
    {
        FlowNodeRunState.Running => "#ffb020",
        FlowNodeRunState.Success => "#2ecc71",
        FlowNodeRunState.Error => "#ff5252",
        _ => "#7a8794",
    };

    public static string GetBadgeLabel(FlowNodeRunState state) => state switch
    {
        FlowNodeRunState.Running => "运行中",
        FlowNodeRunState.Success => "成功",
        FlowNodeRunState.Error => "失败",
        _ => string.Empty,
    };
}
