#ifndef PLCFLOWTRIGGERDIALOG_H
#define PLCFLOWTRIGGERDIALOG_H

#include <QDialog>
#include <QVector>
#include "Settings/PlcFlowTriggerEntry.h"
#include "Settings/PlcVariableEntry.h"

class QTableWidget;

class PlcFlowTriggerDialog : public QDialog
{
    Q_OBJECT

public:
    PlcFlowTriggerDialog(const QVector<PlcVariableEntry> &variables,
                         const QVector<PlcFlowTriggerEntry> &triggers,
                         bool readOnly,
                         QWidget *parent = nullptr);

    QVector<PlcFlowTriggerEntry> triggers() const;

private slots:
    void onAddTrigger();
    void onEditTrigger();
    void onRemoveTrigger();

private:
    void refreshTable();
    int currentRow() const;
    QString variableNameById(const QString &id) const;

    bool m_readOnly;
    QVector<PlcVariableEntry> m_variables;
    QVector<PlcFlowTriggerEntry> m_triggers;
    QTableWidget *m_table;
};

#endif // PLCFLOWTRIGGERDIALOG_H
