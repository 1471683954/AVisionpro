#include "FlowStore.h"

#include <QJsonArray>
#include <QJsonDocument>
#include <QJsonObject>
#include <QSettings>

QVector<FlowMeta> FlowStore::loadFlows()
{
    QVector<FlowMeta> flows;
    QSettings settings;
    settings.beginGroup(QStringLiteral("FlowEditor"));

    const QByteArray flowsJson = settings.value(QStringLiteral("flows")).toByteArray();
    if (!flowsJson.isEmpty()) {
        const QJsonArray array = QJsonDocument::fromJson(flowsJson).array();
        for (const QJsonValue &value : array) {
            const QJsonObject obj = value.toObject();
            FlowMeta meta;
            meta.id = obj.value(QStringLiteral("id")).toString();
            meta.name = obj.value(QStringLiteral("name")).toString();
            if (!meta.id.isEmpty() && !meta.name.isEmpty())
                flows.append(meta);
        }
    } else {
        const QByteArray legacyData = settings.value(QStringLiteral("data")).toByteArray();
        if (!legacyData.isEmpty()) {
            FlowMeta meta;
            meta.id = QStringLiteral("legacy-default");
            meta.name = QStringLiteral("默认流程");
            flows.append(meta);
        }
    }

    settings.endGroup();
    return flows;
}

QString FlowStore::flowNameById(const QString &id)
{
    for (const FlowMeta &meta : loadFlows()) {
        if (meta.id == id)
            return meta.name;
    }
    return QString();
}

QByteArray FlowStore::loadFlowData(const QString &flowId)
{
    QSettings settings;
    settings.beginGroup(QStringLiteral("FlowEditor"));

    const QByteArray flowsJson = settings.value(QStringLiteral("flows")).toByteArray();
    if (!flowsJson.isEmpty()) {
        const QJsonArray array = QJsonDocument::fromJson(flowsJson).array();
        for (const QJsonValue &value : array) {
            const QJsonObject obj = value.toObject();
            if (obj.value(QStringLiteral("id")).toString() == flowId)
                return obj.value(QStringLiteral("data")).toString().toUtf8();
        }
    } else if (flowId == QStringLiteral("legacy-default")) {
        return settings.value(QStringLiteral("data")).toByteArray();
    }

    settings.endGroup();
    return QByteArray();
}
