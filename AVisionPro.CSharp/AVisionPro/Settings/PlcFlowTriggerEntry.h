#ifndef PLCFLOWTRIGGERENTRY_H
#define PLCFLOWTRIGGERENTRY_H

#include <QString>
#include <QUuid>

struct PlcFlowTriggerEntry
{
    QString id;
    QString variableId;
    QString fromValue;
    QString toValue;
    QString flowId;
    bool enabled;

    PlcFlowTriggerEntry()
        : enabled(true)
    {
    }

    static PlcFlowTriggerEntry createNew()
    {
        PlcFlowTriggerEntry entry;
        entry.id = QUuid::createUuid().toString(QUuid::WithoutBraces);
        entry.fromValue = QStringLiteral("0");
        entry.toValue = QStringLiteral("1");
        return entry;
    }

    QString conditionText() const
    {
        return QStringLiteral("%1 → %2").arg(fromValue, toValue);
    }
};

#endif // PLCFLOWTRIGGERENTRY_H
