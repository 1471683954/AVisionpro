#ifndef SERIALSETTINGSDIALOG_H
#define SERIALSETTINGSDIALOG_H

#include <QDialog>
#include <QVector>
#include "Settings/SerialPortEntry.h"

class QComboBox;
class QDoubleSpinBox;
class QLabel;
class QLineEdit;
class QPlainTextEdit;
class QPushButton;
class QTableWidget;

class SerialSettingsDialog : public QDialog
{
    Q_OBJECT

public:
    explicit SerialSettingsDialog(bool readOnly, QWidget *parent = nullptr);

private slots:
    void onAddPort();
    void onEditPort();
    void onRemovePort();
    void onConnectAll();
    void onDisconnectAll();
    void onSendData();
    void onSendMotorCommand();
    void onResetMotorCurrentAngle();
    void onClearReceive();
    void onPortConnectionChanged(const QString &portId, bool connected);
    void onPortDataReceived(const QString &portId, const QByteArray &data);
    void onTableSelectionChanged();

private:
    void loadPorts();
    void savePorts();
    void configureTable();
    void refreshTable();
    void updateConnectionRow(int row);
    int rowForPortId(const QString &portId) const;
    int currentRow() const;
    QString currentPortId() const;
    QString actionButtonText(const QString &portId) const;
    void togglePortConnection(const QString &portId);
    void updateConnectionButtons();
    void updateMotorFramePreview();
    void refreshMotorCurrentAngleSpin();
    void updatePortCurrentAngleCell(int row);
    void appendReceiveText(const QString &portLabel, const QByteArray &data);
    QString nextPortName() const;

    bool m_readOnly;
    QVector<SerialPortEntry> m_ports;

    QPushButton *m_btnConnectAll;
    QPushButton *m_btnDisconnectAll;
    QTableWidget *m_table;
    QComboBox *m_comboTestPort;
    QDoubleSpinBox *m_spinCurrentAngle;
    QPushButton *m_btnResetCurrentAngle;
    QDoubleSpinBox *m_spinSpeed;
    QDoubleSpinBox *m_spinAngle;
    QPushButton *m_btnSendMotor;
    QLabel *m_lblLastFrame;
    QLineEdit *m_editSend;
    QPushButton *m_btnSend;
    QPlainTextEdit *m_editReceive;
    QPushButton *m_btnClearReceive;
};

#endif // SERIALSETTINGSDIALOG_H
