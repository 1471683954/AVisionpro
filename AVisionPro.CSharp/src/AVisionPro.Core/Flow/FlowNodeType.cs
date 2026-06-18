namespace AVisionPro.Core.Flow;

/// <summary>与 Qt 版 FlowNodeType 枚举整数值一致，便于读取现有 flow JSON。</summary>
public enum FlowNodeType
{
    Start = 0,
    ReadPlc,
    ReadImage,
    VisionProcess,
    WritePlc,
    Delay,
    Condition,
    DisplayView,
    End,
    ReadVisionVar,
    WriteVisionVar,
    Branch,
    ConvertAngle,
    HomeAngle,
    SaveImage,
    CSharpScript,
}

public static class FlowNodeTypeNames
{
    public static string GetName(FlowNodeType type) => type switch
    {
        FlowNodeType.ReadPlc => "读 PLC",
        FlowNodeType.ReadImage => "读图像",
        FlowNodeType.VisionProcess => "视觉处理",
        FlowNodeType.WritePlc => "写 PLC",
        FlowNodeType.Delay => "延时",
        FlowNodeType.Condition => "条件判断",
        FlowNodeType.DisplayView => "显示界面",
        FlowNodeType.ReadVisionVar => "读视觉变量",
        FlowNodeType.WriteVisionVar => "写视觉变量",
        FlowNodeType.Branch => "分支",
        FlowNodeType.ConvertAngle => "转角度",
        FlowNodeType.HomeAngle => "回零点",
        FlowNodeType.SaveImage => "存图",
        FlowNodeType.CSharpScript => "C# 脚本",
        FlowNodeType.Start => "开始",
        FlowNodeType.End => "结束",
        _ => "未知模块",
    };
}
