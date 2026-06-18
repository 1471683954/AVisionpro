#ifndef PLCFLOWTRIGGEREDITDIALOG_H
#define PLCFLOWTRIGGEREDITDIALOG_H

#include <QDialog>
#include <QVector>
#include "Settings/PlcFlowTriggerEntry.h"
#include "Settings/PlcVariableEntry.h"
#include "Settings/FlowStore.h"

class QCheckBox;
class QComboBox;
class QLineEdit;

class PlcFlowTriggerEditDialog : public QDialog
{
    Q_OBJECT

public:
    PlcFlowTriggerEditDialog(const PlcFlowTriggerEntry &entry,
                             const QVector<PlcVariableEntry> &variables,
                             const QVector<FlowMeta> &flows,
                             QWidget *parent = nullptr);

    PlcFlowTriggerEntry entry() const;

private:
    PlcFlowTriggerEntry m_entry;
    QComboBox *m_comboVariable;
    QLineEdit *m_editFrom;
    QLineEdit *m_editTo;
    QComboBox *m_comboFlow;
    QCheckBox *m_checkEnabled;
};

#endif // PLCFLOWTRIGGEREDITDIALOG_H
