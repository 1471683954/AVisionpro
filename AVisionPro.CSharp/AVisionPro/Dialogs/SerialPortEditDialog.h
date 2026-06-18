#ifndef SERIALPORTEDITDIALOG_H
#define SERIALPORTEDITDIALOG_H

#include <QDialog>
#include "Settings/SerialPortEntry.h"

class QComboBox;
class QLineEdit;
class QPushButton;

class SerialPortEditDialog : public QDialog
{
    Q_OBJECT

public:
    explicit SerialPortEditDialog(const SerialPortEntry &entry, QWidget *parent = nullptr);

    SerialPortEntry entry() const;

private slots:
    void onRefreshPorts();

private:
    void refreshPortList();

    SerialPortEntry m_entry;
    QLineEdit *m_editName;
    QComboBox *m_comboPort;
    QComboBox *m_comboBaud;
    QComboBox *m_comboDataBits;
    QComboBox *m_comboParity;
    QComboBox *m_comboStopBits;
    QComboBox *m_comboFlowControl;
    QPushButton *m_btnRefreshPorts;
};

#endif // SERIALPORTEDITDIALOG_H
