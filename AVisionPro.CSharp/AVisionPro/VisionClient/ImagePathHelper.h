#ifndef IMAGEPATHHELPER_H
#define IMAGEPATHHELPER_H

#include <QByteArray>
#include <QJsonArray>
#include <QString>
#include <functional>

class ImagePathHelper
{
public:
    using SourceValueResolver = std::function<QString(const QString &sourceNodeId)>;
    using PlcValueResolver = std::function<QString(const QString &variableId)>;

    static QString sanitizePathPart(const QString &text);
    static QString resolvePathSegments(const QJsonArray &segments, const SourceValueResolver &resolveSource,
                                       const PlcValueResolver &resolvePlc = PlcValueResolver());
    static bool saveImageData(const QByteArray &imageData, const QString &filePath, QString *errorMessage = nullptr);
};

#endif // IMAGEPATHHELPER_H
