#ifndef PLCSETTINGSDIALOG_H
#define PLCSETTINGSDIALOG_H

#include <QDialog>
#include <QHash>
#include <QVector>
#include "Settings/PlcVariableEntry.h"

class QLineEdit;
class QPushButton;
class QSpinBox;
class QLabel;
class QTableWidget;

class PlcSettingsDialog : public QDialog
{
    Q_OBJECT

public:
    explicit PlcSettingsDialog(bool readOnly, QWidget *parent = nullptr);

private slots:
    void onConnectionToggled(bool enabled);
    void onAddVariable();
    void onEditVariable();
    void onRemoveVariable();
    void onReadSelected();
    void onWriteSelected();
    void onReadAll();
    void onPlcConnectionChanged(bool connected);
    void onFlowTriggers();

private:
    void loadSettings();
    void saveSettings();
    void refreshVariableTable();
    void connectPlc();
    void updateConnectionToggleUi();
    void updateConnectionUi();
    int currentVariableRow() const;
    void setVariableValue(const QString &id, const QString &value);

    bool m_readOnly;
    bool m_connectionEnabled;
    QVector<PlcVariableEntry> m_variables;
    QHash<QString, QString> m_valueCache;

    QLineEdit *m_editIp;
    QSpinBox *m_spinRack;
    QSpinBox *m_spinSlot;
    QSpinBox *m_spinPollInterval;
    QPushButton *m_btnConnectionToggle;
    QLabel *m_lblStatus;
    QTableWidget *m_table;
    QLineEdit *m_editWriteValue;
};

#endif // PLCSETTINGSDIALOG_H
