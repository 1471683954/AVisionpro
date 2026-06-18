#ifndef PLCVARIABLEEDITDIALOG_H
#define PLCVARIABLEEDITDIALOG_H

#include <QDialog>
#include "Settings/PlcVariableEntry.h"

class QComboBox;
class QLineEdit;
class QSpinBox;

class PlcVariableEditDialog : public QDialog
{
    Q_OBJECT

public:
    explicit PlcVariableEditDialog(const PlcVariableEntry &entry, int defaultDbNumber, QWidget *parent = nullptr);

    PlcVariableEntry entry() const;

private slots:
    void onDataTypeChanged(int index);

private:
    PlcVariableEntry m_entry;
    QLineEdit *m_editName;
    QSpinBox *m_spinDbNumber;
    QSpinBox *m_spinOffset;
    QSpinBox *m_spinByteSize;
    QComboBox *m_comboDataType;
};

#endif // PLCVARIABLEEDITDIALOG_H
