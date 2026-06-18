#ifndef FLOWNODECONFIGDEFAULTS_H
#define FLOWNODECONFIGDEFAULTS_H

#include <QJsonArray>
#include <QJsonObject>
#include "FlowNodeTypes.h"

inline QJsonObject defaultBranchEntry(const QString &name)
{
    QJsonObject entry;
    entry[QStringLiteral("name")] = name;
    entry[QStringLiteral("sourceNodeId")] = QString();
    entry[QStringLiteral("operator")] = QStringLiteral("==");
    entry[QStringLiteral("compareValue")] = QStringLiteral("1");
    entry[QStringLiteral("flowId")] = QString();
    return entry;
}

inline QJsonObject defaultPathSegment(const QString &type = QStringLiteral("fixed"))
{
    QJsonObject segment;
    segment[QStringLiteral("type")] = type;
    if (type == QStringLiteral("fixed"))
        segment[QStringLiteral("value")] = QString();
    else if (type == QStringLiteral("source"))
        segment[QStringLiteral("sourceNodeId")] = QString();
    else if (type == QStringLiteral("plc"))
        segment[QStringLiteral("variableId")] = QString();
    else if (type == QStringLiteral("time"))
        segment[QStringLiteral("format")] = QStringLiteral("yyyyMMdd_HHmmss");
    return segment;
}

inline QJsonObject defaultConfigForNodeType(FlowNodeType type)
{
    QJsonObject config;
    switch (type) {
    case FlowNodeType::ReadPlc:
        config[QStringLiteral("variableId")] = QString();
        break;
    case FlowNodeType::ReadImage:
        config[QStringLiteral("varName")] = QStringLiteral("image");
        break;
    case FlowNodeType::VisionProcess:
        config[QStringLiteral("serverId")] = QString();
        break;
    case FlowNodeType::WritePlc:
        config[QStringLiteral("variableId")] = QString();
        config[QStringLiteral("value")] = QStringLiteral("1");
        break;
    case FlowNodeType::Branch: {
        QJsonArray branches;
        branches.append(defaultBranchEntry(QStringLiteral("分支1")));
        branches.append(defaultBranchEntry(QStringLiteral("分支2")));
        config[QStringLiteral("branches")] = branches;
        break;
    }
    case FlowNodeType::Delay:
        config[QStringLiteral("delayMs")] = 500;
        break;
    case FlowNodeType::DisplayView:
        config[QStringLiteral("sourceNodeId")] = QString();
        config[QStringLiteral("boolSourceNodeId")] = QString();
        config[QStringLiteral("windowIndex")] = 0;
        break;
    case FlowNodeType::ReadVisionVar:
        config[QStringLiteral("serverId")] = QString();
        config[QStringLiteral("varName")] = QString();
        config[QStringLiteral("valueType")] = QString();
        break;
    case FlowNodeType::WriteVisionVar:
        config[QStringLiteral("serverId")] = QString();
        config[QStringLiteral("varName")] = QString();
        config[QStringLiteral("value")] = QString();
        config[QStringLiteral("valueType")] = QString();
        break;
    case FlowNodeType::ConvertAngle:
        config[QStringLiteral("angle")] = 0.0;
        config[QStringLiteral("sourceNodeId")] = QString();
        config[QStringLiteral("serialPortId")] = QString();
        config[QStringLiteral("speed")] = 100.0;
        break;
    case FlowNodeType::HomeAngle:
        config[QStringLiteral("angle")] = 0.0;
        config[QStringLiteral("sourceNodeId")] = QString();
        config[QStringLiteral("serialPortId")] = QString();
        config[QStringLiteral("speed")] = 100.0;
        break;
    case FlowNodeType::SaveImage: {
        config[QStringLiteral("sourceNodeId")] = QString();
        config[QStringLiteral("saveFolder")] = QString();
        QJsonArray segments;
        QJsonObject timeSegment;
        timeSegment[QStringLiteral("type")] = QStringLiteral("time");
        timeSegment[QStringLiteral("format")] = QStringLiteral("yyyyMMdd_HHmmss");
        segments.append(timeSegment);
        QJsonObject extSegment;
        extSegment[QStringLiteral("type")] = QStringLiteral("fixed");
        extSegment[QStringLiteral("value")] = QStringLiteral(".png");
        segments.append(extSegment);
        config[QStringLiteral("pathSegments")] = segments;
        break;
    }
    default:
        break;
    }
    config[QStringLiteral("enabled")] = true;
    return config;
}

#endif // FLOWNODECONFIGDEFAULTS_H
