#include "ImagePathHelper.h"

#include <QDateTime>
#include <QDir>
#include <QFileInfo>
#include <QJsonObject>
#include <QPixmap>
#include <QRegularExpression>

QString ImagePathHelper::sanitizePathPart(const QString &text)
{
    QString cleaned = text.trimmed();
    cleaned.replace(QRegularExpression(QStringLiteral(R"([\\/:*?"<>|])")), QStringLiteral("_"));
    return cleaned;
}

QString ImagePathHelper::resolvePathSegments(const QJsonArray &segments,
                                             const SourceValueResolver &resolveSource,
                                             const PlcValueResolver &resolvePlc)
{
    QString path;
    for (const QJsonValue &value : segments) {
        const QJsonObject segment = value.toObject();
        const QString type = segment.value(QStringLiteral("type")).toString(QStringLiteral("fixed"));
        if (type == QStringLiteral("fixed")) {
            path += segment.value(QStringLiteral("value")).toString();
        } else if (type == QStringLiteral("source")) {
            if (resolveSource)
                path += sanitizePathPart(resolveSource(segment.value(QStringLiteral("sourceNodeId")).toString()));
        } else if (type == QStringLiteral("plc")) {
            if (resolvePlc)
                path += sanitizePathPart(resolvePlc(segment.value(QStringLiteral("variableId")).toString()));
        } else if (type == QStringLiteral("time")) {
            const QString format = segment.value(QStringLiteral("format"))
                                       .toString(QStringLiteral("yyyyMMdd_HHmmss"));
            path += QDateTime::currentDateTime().toString(format);
        }
    }
    return path;
}

bool ImagePathHelper::saveImageData(const QByteArray &imageData, const QString &filePath,
                                    QString *errorMessage)
{
    if (imageData.isEmpty()) {
        if (errorMessage)
            *errorMessage = QStringLiteral("图像数据为空");
        return false;
    }

    QPixmap pixmap;
    if (!pixmap.loadFromData(imageData)) {
        if (errorMessage)
            *errorMessage = QStringLiteral("图像解码失败");
        return false;
    }

    const QFileInfo fileInfo(filePath);
    const QDir dir = fileInfo.dir();
    if (!dir.exists() && !QDir().mkpath(dir.absolutePath())) {
        if (errorMessage)
            *errorMessage = QStringLiteral("无法创建目录: %1").arg(dir.absolutePath());
        return false;
    }

    if (!pixmap.save(filePath)) {
        if (errorMessage)
            *errorMessage = QStringLiteral("保存图像失败: %1").arg(filePath);
        return false;
    }
    return true;
}
