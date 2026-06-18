#ifndef FLOWNODETYPES_H
#define FLOWNODETYPES_H

#include <QString>
#include <QColor>
#include <QVector>

enum class FlowNodeRunState {
    Idle = 0,
    Running,
    Success,
    Error
};

enum class FlowNodeType {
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
    SaveImage
};

enum class FlowNodeCategory {
    Control = 0,
    Plc,
    Vision,
    Logic,
    Serial
};

inline FlowNodeCategory flowNodeCategory(FlowNodeType type)
{
    switch (type) {
    case FlowNodeType::Start:
    case FlowNodeType::End:
    case FlowNodeType::Delay:
        return FlowNodeCategory::Control;
    case FlowNodeType::ReadPlc:
    case FlowNodeType::WritePlc:
        return FlowNodeCategory::Plc;
    case FlowNodeType::ReadImage:
    case FlowNodeType::VisionProcess:
    case FlowNodeType::DisplayView:
    case FlowNodeType::ReadVisionVar:
    case FlowNodeType::WriteVisionVar:
    case FlowNodeType::SaveImage:
        return FlowNodeCategory::Vision;
    case FlowNodeType::Condition:
    case FlowNodeType::Branch:
        return FlowNodeCategory::Logic;
    case FlowNodeType::ConvertAngle:
    case FlowNodeType::HomeAngle:
        return FlowNodeCategory::Serial;
    }
    return FlowNodeCategory::Control;
}

inline QString flowNodeCategoryName(FlowNodeCategory category)
{
    switch (category) {
    case FlowNodeCategory::Plc:
        return QStringLiteral("PLC 通信");
    case FlowNodeCategory::Vision:
        return QStringLiteral("视觉处理");
    case FlowNodeCategory::Logic:
        return QStringLiteral("逻辑控制");
    case FlowNodeCategory::Serial:
        return QStringLiteral("串口通信");
    default:
        return QStringLiteral("流程控制");
    }
}

inline QString flowNodeTypeName(FlowNodeType type)
{
    switch (type) {
    case FlowNodeType::ReadPlc:
        return QStringLiteral("读 PLC");
    case FlowNodeType::ReadImage:
        return QStringLiteral("读图像");
    case FlowNodeType::VisionProcess:
        return QStringLiteral("视觉处理");
    case FlowNodeType::WritePlc:
        return QStringLiteral("写 PLC");
    case FlowNodeType::Delay:
        return QStringLiteral("延时");
    case FlowNodeType::Condition:
        return QStringLiteral("条件判断");
    case FlowNodeType::Branch:
        return QStringLiteral("分支");
    case FlowNodeType::ConvertAngle:
        return QStringLiteral("转角度");
    case FlowNodeType::HomeAngle:
        return QStringLiteral("回零点");
    case FlowNodeType::SaveImage:
        return QStringLiteral("存图");
    case FlowNodeType::DisplayView:
        return QStringLiteral("显示界面");
    case FlowNodeType::ReadVisionVar:
        return QStringLiteral("读视觉变量");
    case FlowNodeType::WriteVisionVar:
        return QStringLiteral("写视觉变量");
    default:
        return QStringLiteral("未知模块");
    }
}

inline QString flowNodeTypeIcon(FlowNodeType type)
{
    switch (type) {
    case FlowNodeType::ReadPlc:
        return QStringLiteral("↓");
    case FlowNodeType::WritePlc:
        return QStringLiteral("↑");
    case FlowNodeType::ReadImage:
        return QStringLiteral("📷");
    case FlowNodeType::VisionProcess:
        return QStringLiteral("⚙");
    case FlowNodeType::DisplayView:
        return QStringLiteral("🖼");
    case FlowNodeType::ReadVisionVar:
        return QStringLiteral("R");
    case FlowNodeType::WriteVisionVar:
        return QStringLiteral("W");
    case FlowNodeType::Delay:
        return QStringLiteral("⏱");
    case FlowNodeType::Condition:
        return QStringLiteral("?");
    case FlowNodeType::Branch:
        return QStringLiteral("⑂");
    case FlowNodeType::ConvertAngle:
        return QStringLiteral("∠");
    case FlowNodeType::HomeAngle:
        return QStringLiteral("⌂");
    case FlowNodeType::SaveImage:
        return QStringLiteral("💾");
    default:
        return QStringLiteral("●");
    }
}

inline QString flowNodeTypeHint(FlowNodeType type)
{
    switch (type) {
    case FlowNodeType::ReadPlc:
        return QStringLiteral("读取 PLC 变量");
    case FlowNodeType::WritePlc:
        return QStringLiteral("写入 PLC 变量");
    case FlowNodeType::ReadImage:
        return QStringLiteral("读取视觉图像变量");
    case FlowNodeType::VisionProcess:
        return QStringLiteral("触发视觉方案执行");
    case FlowNodeType::DisplayView:
        return QStringLiteral("显示 mat 图像到窗口");
    case FlowNodeType::ReadVisionVar:
        return QStringLiteral("读取视觉输出变量");
    case FlowNodeType::WriteVisionVar:
        return QStringLiteral("写入视觉输入变量");
    case FlowNodeType::Delay:
        return QStringLiteral("等待指定毫秒");
    case FlowNodeType::Condition:
        return QStringLiteral("条件分支判断");
    case FlowNodeType::Branch:
        return QStringLiteral("按 PLC 或视觉变量条件分支（支持 bool）");
    case FlowNodeType::ConvertAngle:
        return QStringLiteral("发送绝对目标角，并更新串口当前角度");
    case FlowNodeType::HomeAngle:
        return QStringLiteral("按输入角度转动后将当前角度归零");
    case FlowNodeType::SaveImage:
        return QStringLiteral("读取 mat 图像并按拼接路径保存");
    default:
        return QStringLiteral("流程模块");
    }
}

inline QVector<FlowNodeType> flowNodeTypesInCategory(FlowNodeCategory category)
{
    static const FlowNodeType kAll[] = {
        FlowNodeType::Delay,
        FlowNodeType::Branch,
        FlowNodeType::ReadPlc,
        FlowNodeType::WritePlc,
        FlowNodeType::ReadImage,
        FlowNodeType::VisionProcess,
        FlowNodeType::DisplayView,
        FlowNodeType::ReadVisionVar,
        FlowNodeType::WriteVisionVar,
        FlowNodeType::ConvertAngle,
        FlowNodeType::HomeAngle,
        FlowNodeType::SaveImage,
    };

    QVector<FlowNodeType> result;
    for (FlowNodeType type : kAll) {
        if (flowNodeCategory(type) == category)
            result.append(type);
    }
    return result;
}

inline QColor flowNodeCategoryColor(FlowNodeCategory category)
{
    switch (category) {
    case FlowNodeCategory::Plc:
        return QColor(QStringLiteral("#1a6bb5"));
    case FlowNodeCategory::Vision:
        return QColor(QStringLiteral("#7b52ab"));
    case FlowNodeCategory::Logic:
        return QColor(QStringLiteral("#c9922a"));
    case FlowNodeCategory::Serial:
        return QColor(QStringLiteral("#3a8a7a"));
    default:
        return QColor(QStringLiteral("#2a9d6e"));
    }
}

inline QColor flowNodeTypeColor(FlowNodeType type)
{
    switch (type) {
    case FlowNodeType::ReadPlc:
    case FlowNodeType::WritePlc:
        return QColor(QStringLiteral("#2d6a9f"));
    case FlowNodeType::ReadImage:
    case FlowNodeType::VisionProcess:
    case FlowNodeType::ReadVisionVar:
    case FlowNodeType::WriteVisionVar:
        return QColor(QStringLiteral("#6a4fa0"));
    case FlowNodeType::Condition:
    case FlowNodeType::Branch:
        return QColor(QStringLiteral("#b8860b"));
    case FlowNodeType::ConvertAngle:
    case FlowNodeType::HomeAngle:
        return QColor(QStringLiteral("#2f8f78"));
    case FlowNodeType::SaveImage:
        return QColor(QStringLiteral("#5a7a9a"));
    case FlowNodeType::DisplayView:
        return QColor(QStringLiteral("#c06030"));
    case FlowNodeType::Delay:
        return QColor(QStringLiteral("#4a6078"));
    default:
        return QColor(QStringLiteral("#3d5a73"));
    }
}

inline bool flowNodeProducesOutput(FlowNodeType type)
{
    switch (type) {
    case FlowNodeType::ReadPlc:
    case FlowNodeType::WritePlc:
    case FlowNodeType::ReadImage:
    case FlowNodeType::VisionProcess:
    case FlowNodeType::DisplayView:
    case FlowNodeType::ReadVisionVar:
    case FlowNodeType::WriteVisionVar:
    case FlowNodeType::Delay:
    case FlowNodeType::Branch:
    case FlowNodeType::ConvertAngle:
    case FlowNodeType::HomeAngle:
    case FlowNodeType::SaveImage:
        return true;
    default:
        return false;
    }
}

inline QString branchIndexMark(int index)
{
    return QString::number(index + 1);
}

inline QString formatExecutionDurationMs(qint64 ms)
{
    if (ms < 0)
        return QStringLiteral("--");
    if (ms < 1000)
        return QStringLiteral("%1ms").arg(ms);
    if (ms < 10000)
        return QStringLiteral("%1.%2s").arg(ms / 1000).arg((ms % 1000) / 100);
    return QStringLiteral("%1s").arg(ms / 1000);
}

inline QString flowNodeRunStateName(FlowNodeRunState state)
{
    switch (state) {
    case FlowNodeRunState::Running:
        return QStringLiteral("运行中");
    case FlowNodeRunState::Success:
        return QStringLiteral("成功");
    case FlowNodeRunState::Error:
        return QStringLiteral("报错");
    default:
        return QStringLiteral("未运行");
    }
}

inline QColor flowNodeRunStateColor(FlowNodeRunState state)
{
    switch (state) {
    case FlowNodeRunState::Running:
        return QColor(QStringLiteral("#ffd060"));
    case FlowNodeRunState::Success:
        return QColor(QStringLiteral("#3ddc84"));
    case FlowNodeRunState::Error:
        return QColor(QStringLiteral("#ff6060"));
    default:
        return QColor(QStringLiteral("#7a8794"));
    }
}

#endif // FLOWNODETYPES_H
