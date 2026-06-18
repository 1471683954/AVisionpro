#ifndef FLOWSTORE_H
#define FLOWSTORE_H

#include <QVector>
#include <QString>

struct FlowMeta {
    QString id;
    QString name;
};

class FlowStore
{
public:
    static QVector<FlowMeta> loadFlows();
    static QString flowNameById(const QString &id);
    static QByteArray loadFlowData(const QString &flowId);
};

#endif // FLOWSTORE_H
