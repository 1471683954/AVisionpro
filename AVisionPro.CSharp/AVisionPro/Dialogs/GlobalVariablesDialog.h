#ifndef GLOBALVARIABLESDIALOG_H
#define GLOBALVARIABLESDIALOG_H

#include <QDialog>
#include <QVector>
#include "Settings/GlobalVariableEntry.h"

class QListWidget;
class QTableWidget;
class QLineEdit;

class GlobalVariablesDialog : public QDialog
{
    Q_OBJECT

public:
    explicit GlobalVariablesDialog(bool readOnly, QWidget *parent = nullptr);

private slots:
    void onGroupSelectionChanged();
    void onAddGroup();
    void onRenameGroup();
    void onRemoveGroup();
    void onAddVariable();
    void onEditVariable();
    void onRemoveVariable();
    void onApplyValue();
    void onSearchChanged(const QString &text);

private:
    void loadFromSettings();
    void saveToSettings();
    void refreshGroupList();
    void refreshVariableTable();
    QString currentGroupId() const;
    QVector<GlobalVariableEntry> variablesForCurrentGroup() const;
    int variableRowToIndex(int row) const;
    bool ensureEditable();

    bool m_readOnly;
    QVector<GlobalVariableGroup> m_groups;
    QVector<GlobalVariableEntry> m_variables;

    QListWidget *m_groupList;
    QTableWidget *m_table;
    QLineEdit *m_editSearch;
    QLineEdit *m_editValue;
};

#endif // GLOBALVARIABLESDIALOG_H
