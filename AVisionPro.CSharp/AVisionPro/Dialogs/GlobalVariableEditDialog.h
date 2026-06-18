#ifndef GLOBALVARIABLEEDITDIALOG_H
#define GLOBALVARIABLEEDITDIALOG_H

#include <QDialog>
#include "Settings/GlobalVariableEntry.h"

class QComboBox;
class QLineEdit;
class QTextEdit;

class GlobalVariableEditDialog : public QDialog
{
    Q_OBJECT

public:
    explicit GlobalVariableEditDialog(const GlobalVariableEntry &entry, QWidget *parent = nullptr);

    GlobalVariableEntry entry() const;

private slots:
    void onDataTypeChanged(int index);

private:
    GlobalVariableEntry m_entry;
    QLineEdit *m_editName;
    QComboBox *m_comboDataType;
    QLineEdit *m_editValue;
    QTextEdit *m_editDescription;
};

#endif // GLOBALVARIABLEEDITDIALOG_H
