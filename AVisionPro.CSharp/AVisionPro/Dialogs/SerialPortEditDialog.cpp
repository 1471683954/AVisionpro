#include "SerialPortEditDialog.h"

#include <QComboBox>
#include <QDialogButtonBox>
#include <QFormLayout>
#include <QHBoxLayout>
#include <QLineEdit>
#include <QMessageBox>
#include <QPushButton>
#include <QSerialPortInfo>
#include <QUuid>
#include <QVBoxLayout>

namespace {

void fillComboItems(QComboBox *combo, const QStringList &labels, const QStringList &values,
                    const QString &currentValue)
{
    combo->clear();
    for (int i = 0; i < labels.size() && i < values.size(); ++i)
        combo->addItem(labels.at(i), values.at(i));
    const int index = combo->findData(currentValue);
    combo->setCurrentIndex(index >= 0 ? index : 0);
}

} // namespace

SerialPortEditDialog::SerialPortEditDialog(const SerialPortEntry &entry, QWidget *parent)
    : QDialog(parent)
    , m_entry(entry)
{
    setWindowTitle(entry.id.isEmpty() ? QStringLiteral("添加串口")
                                      : QStringLiteral("编辑串口"));
    setModal(true);
    resize(460, 320);

    m_editName = new QLineEdit(entry.name, this);
    m_comboPort = new QComboBox(this);
    m_comboPort->setMinimumWidth(220);
    m_btnRefreshPorts = new QPushButton(QStringLiteral("刷新"), this);
    connect(m_btnRefreshPorts, &QPushButton::clicked, this, &SerialPortEditDialog::onRefreshPorts);

    auto *portRow = new QHBoxLayout;
    portRow->setSpacing(8);
    portRow->addWidget(m_comboPort, 1);
    portRow->addWidget(m_btnRefreshPorts);

    m_comboBaud = new QComboBox(this);
    m_comboDataBits = new QComboBox(this);
    m_comboParity = new QComboBox(this);
    m_comboStopBits = new QComboBox(this);
    m_comboFlowControl = new QComboBox(this);

    fillComboItems(m_comboBaud,
                   {QStringLiteral("9600"), QStringLiteral("19200"), QStringLiteral("38400"),
                    QStringLiteral("57600"), QStringLiteral("115200")},
                   {QStringLiteral("9600"), QStringLiteral("19200"), QStringLiteral("38400"),
                    QStringLiteral("57600"), QStringLiteral("115200")},
                   QString::number(entry.baudRate));

    fillComboItems(m_comboDataBits,
                   {QStringLiteral("5"), QStringLiteral("6"), QStringLiteral("7"), QStringLiteral("8")},
                   {QStringLiteral("5"), QStringLiteral("6"), QStringLiteral("7"), QStringLiteral("8")},
                   QString::number(entry.dataBits));

    fillComboItems(m_comboParity,
                   {QStringLiteral("无"), QStringLiteral("偶"), QStringLiteral("奇"),
                    QStringLiteral("Space"), QStringLiteral("Mark")},
                   {QStringLiteral("none"), QStringLiteral("even"), QStringLiteral("odd"),
                    QStringLiteral("space"), QStringLiteral("mark")},
                   entry.parity);

    fillComboItems(m_comboStopBits,
                   {QStringLiteral("1"), QStringLiteral("1.5"), QStringLiteral("2")},
                   {QStringLiteral("1"), QStringLiteral("1.5"), QStringLiteral("2")},
                   entry.stopBits);

    fillComboItems(m_comboFlowControl,
                   {QStringLiteral("无"), QStringLiteral("硬件"), QStringLiteral("软件")},
                   {QStringLiteral("none"), QStringLiteral("hardware"), QStringLiteral("software")},
                   entry.flowControl);

    auto *formLayout = new QFormLayout;
    formLayout->setSpacing(10);
    formLayout->addRow(QStringLiteral("名称:"), m_editName);
    formLayout->addRow(QStringLiteral("串口:"), portRow);
    formLayout->addRow(QStringLiteral("波特率:"), m_comboBaud);
    formLayout->addRow(QStringLiteral("数据位:"), m_comboDataBits);
    formLayout->addRow(QStringLiteral("校验位:"), m_comboParity);
    formLayout->addRow(QStringLiteral("停止位:"), m_comboStopBits);
    formLayout->addRow(QStringLiteral("流控制:"), m_comboFlowControl);

    auto *buttonBox = new QDialogButtonBox(QDialogButtonBox::Ok | QDialogButtonBox::Cancel, this);
    connect(buttonBox, &QDialogButtonBox::accepted, this, [this]() {
        if (m_editName->text().trimmed().isEmpty()) {
            QMessageBox::warning(this, QStringLiteral("参数错误"), QStringLiteral("请输入串口名称"));
            return;
        }
        if (m_comboPort->currentData().toString().isEmpty()) {
            QMessageBox::warning(this, QStringLiteral("参数错误"), QStringLiteral("请选择有效串口"));
            return;
        }
        accept();
    });
    connect(buttonBox, &QDialogButtonBox::rejected, this, &QDialog::reject);

    auto *mainLayout = new QVBoxLayout(this);
    mainLayout->addLayout(formLayout);
    mainLayout->addWidget(buttonBox);

    refreshPortList();
}

SerialPortEntry SerialPortEditDialog::entry() const
{
    SerialPortEntry result = m_entry;
    if (result.id.isEmpty())
        result.id = QUuid::createUuid().toString(QUuid::WithoutBraces);
    result.name = m_editName->text().trimmed();
    result.portName = m_comboPort->currentData().toString();
    result.baudRate = m_comboBaud->currentData().toString().toInt();
    result.dataBits = m_comboDataBits->currentData().toString().toInt();
    result.parity = m_comboParity->currentData().toString();
    result.stopBits = m_comboStopBits->currentData().toString();
    result.flowControl = m_comboFlowControl->currentData().toString();
    return result;
}

void SerialPortEditDialog::onRefreshPorts()
{
    refreshPortList();
}

void SerialPortEditDialog::refreshPortList()
{
    const QString current = m_comboPort->currentData().toString();
    m_comboPort->clear();

    const QList<QSerialPortInfo> ports = QSerialPortInfo::availablePorts();
    for (const QSerialPortInfo &info : ports) {
        const QString label = info.description().isEmpty()
                                  ? info.portName()
                                  : QStringLiteral("%1 (%2)").arg(info.portName(), info.description());
        m_comboPort->addItem(label, info.portName());
    }

    if (m_comboPort->count() == 0)
        m_comboPort->addItem(QStringLiteral("（未检测到串口）"), QString());

    int index = m_comboPort->findData(m_entry.portName);
    if (index < 0 && !current.isEmpty())
        index = m_comboPort->findData(current);
    if (index >= 0)
        m_comboPort->setCurrentIndex(index);
}
