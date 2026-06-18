#include "SerialSettingsDialog.h"
#include "SerialPortEditDialog.h"
#include "SerialClient/SerialClient.h"
#include "SerialClient/SerialClientManager.h"
#include "SerialClient/AngleConverter.h"
#include "SerialClient/SerialHelper.h"
#include "Settings/AppSettings.h"
#include "Settings/AppSettingsSignals.h"

#include <QAbstractItemView>
#include <QColor>
#include <QComboBox>
#include <QDialogButtonBox>
#include <QDoubleSpinBox>
#include <QFormLayout>
#include <QGroupBox>
#include <QHBoxLayout>
#include <QHeaderView>
#include <QLabel>
#include <QLineEdit>
#include <QItemSelectionModel>
#include <QMessageBox>
#include <QPlainTextEdit>
#include <QPushButton>
#include <QTableWidget>
#include <QTableWidgetItem>
#include <QTextCursor>
#include <QVBoxLayout>

namespace {

QWidget *wrapTableButton(QWidget *parent, QPushButton *button)
{
    auto *container = new QWidget(parent);
    auto *layout = new QHBoxLayout(container);
    layout->setContentsMargins(4, 4, 4, 4);
    layout->setSpacing(0);
    layout->addWidget(button);
    return container;
}

QColor statusColor(bool connected)
{
    return connected ? QColor(QStringLiteral("#5dd39e")) : QColor(QStringLiteral("#9aa8b8"));
}

} // namespace

SerialSettingsDialog::SerialSettingsDialog(bool readOnly, QWidget *parent)
    : QDialog(parent)
    , m_readOnly(readOnly)
{
    setWindowTitle(QStringLiteral("串口通信设置"));
    setModal(true);
    resize(920, 680);
    setMinimumSize(820, 560);

    m_btnConnectAll = new QPushButton(QStringLiteral("全部连接"), this);
    m_btnDisconnectAll = new QPushButton(QStringLiteral("全部断开"), this);
    m_btnConnectAll->setMinimumWidth(96);
    m_btnDisconnectAll->setMinimumWidth(96);
    connect(m_btnConnectAll, &QPushButton::clicked, this, &SerialSettingsDialog::onConnectAll);
    connect(m_btnDisconnectAll, &QPushButton::clicked, this, &SerialSettingsDialog::onDisconnectAll);

    auto *connRow = new QHBoxLayout;
    connRow->setSpacing(10);
    connRow->addWidget(m_btnConnectAll);
    connRow->addWidget(m_btnDisconnectAll);
    connRow->addStretch();

    m_table = new QTableWidget(this);
    configureTable();
    connect(m_table->selectionModel(), &QItemSelectionModel::selectionChanged, this,
            &SerialSettingsDialog::onTableSelectionChanged);

    auto *btnAdd = new QPushButton(QStringLiteral("添加"), this);
    auto *btnEdit = new QPushButton(QStringLiteral("编辑"), this);
    auto *btnRemove = new QPushButton(QStringLiteral("删除"), this);
    connect(btnAdd, &QPushButton::clicked, this, &SerialSettingsDialog::onAddPort);
    connect(btnEdit, &QPushButton::clicked, this, &SerialSettingsDialog::onEditPort);
    connect(btnRemove, &QPushButton::clicked, this, &SerialSettingsDialog::onRemovePort);

    auto *btnRow = new QHBoxLayout;
    btnRow->setSpacing(8);
    btnRow->addWidget(btnAdd);
    btnRow->addWidget(btnEdit);
    btnRow->addWidget(btnRemove);
    btnRow->addStretch();

    auto *listHint = new QLabel(
        QStringLiteral("可配置多个串口并分别连接；电机控制与收发测试需手动选择目标串口。"),
        this);
    listHint->setWordWrap(true);
    listHint->setStyleSheet(QStringLiteral("color: #8a9aaa; font-size: 12px;"));

    m_comboTestPort = new QComboBox(this);
    m_comboTestPort->setMinimumWidth(220);
    connect(m_comboTestPort, QOverload<int>::of(&QComboBox::currentIndexChanged), this,
            [this](int) {
                refreshMotorCurrentAngleSpin();
                updateMotorFramePreview();
            });

    m_spinCurrentAngle = new QDoubleSpinBox(this);
    m_spinCurrentAngle->setRange(-99999.0, 99999.0);
    m_spinCurrentAngle->setDecimals(3);
    m_spinCurrentAngle->setSuffix(QStringLiteral(" °"));
    m_spinCurrentAngle->setMinimumWidth(180);
    m_spinCurrentAngle->setMinimumHeight(40);
    connect(m_spinCurrentAngle, QOverload<double>::of(&QDoubleSpinBox::valueChanged), this,
            [this](double value) {
                const QString portId = currentPortId();
                if (!portId.isEmpty())
                    AppSettings::instance()->setMotorCurrentAngle(portId, value);
                updateMotorFramePreview();
            });
    connect(AppSettingsSignals::instance(), &AppSettingsSignals::motorCurrentAngleChanged, this,
            [this](const QString &portId, double angle) {
                const int row = rowForPortId(portId);
                if (row >= 0)
                    m_ports[row].currentAngle = angle;
                updatePortCurrentAngleCell(row);
                if (portId == currentPortId())
                    refreshMotorCurrentAngleSpin();
                updateMotorFramePreview();
            });

    m_btnResetCurrentAngle = new QPushButton(QStringLiteral("设为零"), this);
    m_btnResetCurrentAngle->setMinimumWidth(72);
    connect(m_btnResetCurrentAngle, &QPushButton::clicked, this, &SerialSettingsDialog::onResetMotorCurrentAngle);

    m_spinSpeed = new QDoubleSpinBox(this);
    m_spinSpeed->setRange(0.0, 100.0);
    m_spinSpeed->setDecimals(0);
    m_spinSpeed->setSuffix(QStringLiteral(" %"));
    m_spinSpeed->setValue(100.0);
    m_spinSpeed->setMinimumWidth(180);
    m_spinSpeed->setMinimumHeight(40);

    m_spinAngle = new QDoubleSpinBox(this);
    m_spinAngle->setRange(-99999.0, 99999.0);
    m_spinAngle->setDecimals(3);
    m_spinAngle->setSuffix(QStringLiteral(" °"));
    m_spinAngle->setValue(0.0);
    m_spinAngle->setMinimumWidth(180);
    m_spinAngle->setMinimumHeight(40);

    m_btnSendMotor = new QPushButton(QStringLiteral("发送电机指令"), this);
    connect(m_btnSendMotor, &QPushButton::clicked, this, &SerialSettingsDialog::onSendMotorCommand);
    connect(m_spinSpeed, QOverload<double>::of(&QDoubleSpinBox::valueChanged), this,
            [this](double) { updateMotorFramePreview(); });
    connect(m_spinAngle, QOverload<double>::of(&QDoubleSpinBox::valueChanged), this,
            [this](double) { updateMotorFramePreview(); });

    m_lblLastFrame = new QLabel(QStringLiteral("待发帧: —"), this);
    m_lblLastFrame->setWordWrap(true);
    m_lblLastFrame->setTextInteractionFlags(Qt::TextSelectableByMouse);
    m_lblLastFrame->setStyleSheet(QStringLiteral("color: #9ab0c8; font-family: monospace; font-size: 12px;"));

    auto *motorForm = new QFormLayout;
    motorForm->setSpacing(10);
    motorForm->addRow(QStringLiteral("目标串口:"), m_comboTestPort);
    auto *currentRow = new QHBoxLayout;
    currentRow->addWidget(m_spinCurrentAngle, 1);
    currentRow->addWidget(m_btnResetCurrentAngle);
    motorForm->addRow(QStringLiteral("当前角度:"), currentRow);
    motorForm->addRow(QStringLiteral("目标角度:"), m_spinAngle);
    motorForm->addRow(QStringLiteral("速度:"), m_spinSpeed);

    auto *motorBtnRow = new QHBoxLayout;
    motorBtnRow->addStretch();
    motorBtnRow->addWidget(m_btnSendMotor);

    auto *motorGroup = new QGroupBox(QStringLiteral("电机控制（速度 / 角度）"), this);
    auto *motorLayout = new QVBoxLayout(motorGroup);
    motorLayout->addLayout(motorForm);
    motorLayout->addWidget(m_lblLastFrame);
    motorLayout->addLayout(motorBtnRow);

    m_editSend = new QLineEdit(this);
    m_editSend->setPlaceholderText(QStringLiteral("输入要发送的文本，支持 \\n \\r \\t 转义"));
    m_btnSend = new QPushButton(QStringLiteral("发送"), this);
    connect(m_btnSend, &QPushButton::clicked, this, &SerialSettingsDialog::onSendData);

    auto *sendRow = new QHBoxLayout;
    sendRow->setSpacing(8);
    sendRow->addWidget(m_editSend, 1);
    sendRow->addWidget(m_btnSend);

    m_editReceive = new QPlainTextEdit(this);
    m_editReceive->setReadOnly(true);
    m_editReceive->setMinimumHeight(140);

    m_btnClearReceive = new QPushButton(QStringLiteral("清空接收"), this);
    connect(m_btnClearReceive, &QPushButton::clicked, this, &SerialSettingsDialog::onClearReceive);

    auto *recvBtnRow = new QHBoxLayout;
    recvBtnRow->addStretch();
    recvBtnRow->addWidget(m_btnClearReceive);

    auto *testGroup = new QGroupBox(QStringLiteral("收发测试"), this);
    auto *testLayout = new QVBoxLayout(testGroup);
    testLayout->addLayout(sendRow);
    testLayout->addWidget(m_editReceive, 1);
    testLayout->addLayout(recvBtnRow);

    auto *buttonBox = new QDialogButtonBox(QDialogButtonBox::Save | QDialogButtonBox::Cancel, this);
    connect(buttonBox, &QDialogButtonBox::accepted, this, [this]() {
        if (m_readOnly) {
            reject();
            return;
        }
        if (m_ports.isEmpty()) {
            QMessageBox::warning(this, QStringLiteral("保存失败"), QStringLiteral("至少保留一个串口配置"));
            return;
        }
        savePorts();
        SerialClientManager::instance()->syncPorts();
        accept();
    });
    connect(buttonBox, &QDialogButtonBox::rejected, this, &QDialog::reject);

    if (m_readOnly) {
        buttonBox->button(QDialogButtonBox::Save)->setText(QStringLiteral("关闭"));
        btnAdd->setEnabled(false);
        btnEdit->setEnabled(false);
        btnRemove->setEnabled(false);
        m_btnConnectAll->setEnabled(false);
        m_btnDisconnectAll->setEnabled(false);
        m_btnSendMotor->setEnabled(false);
        m_spinSpeed->setEnabled(false);
        m_spinAngle->setEnabled(false);
        m_spinCurrentAngle->setEnabled(false);
        m_btnResetCurrentAngle->setEnabled(false);
        m_btnSend->setEnabled(false);
        m_editSend->setReadOnly(true);
    }

    SerialClientManager *manager = SerialClientManager::instance();
    connect(manager, &SerialClientManager::portConnectionChanged, this,
            &SerialSettingsDialog::onPortConnectionChanged);
    connect(manager, &SerialClientManager::portDataReceived, this,
            &SerialSettingsDialog::onPortDataReceived);

    auto *mainLayout = new QVBoxLayout(this);
    mainLayout->setContentsMargins(16, 16, 16, 16);
    mainLayout->setSpacing(12);
    mainLayout->addLayout(connRow);
    mainLayout->addWidget(m_table, 1);
    mainLayout->addLayout(btnRow);
    mainLayout->addWidget(listHint);
    mainLayout->addWidget(motorGroup);
    mainLayout->addWidget(testGroup);
    mainLayout->addWidget(buttonBox);

    loadPorts();
    refreshTable();
    updateConnectionButtons();
    updateMotorFramePreview();
}

void SerialSettingsDialog::loadPorts()
{
    m_ports = AppSettings::instance()->serialPorts();
}

void SerialSettingsDialog::savePorts()
{
    AppSettings *settings = AppSettings::instance();
    for (SerialPortEntry &entry : m_ports) {
        const int idx = settings->indexOfSerialPort(entry.id);
        if (idx < 0)
            continue;
        const SerialPortEntry &saved = settings->serialPortAt(idx);
        entry.connectionEnabled = saved.connectionEnabled;
        entry.currentAngle = saved.currentAngle;
    }

    settings->setSerialPorts(m_ports);
    settings->save();
}

void SerialSettingsDialog::configureTable()
{
    m_table->setColumnCount(6);
    m_table->setHorizontalHeaderLabels({
        QStringLiteral("名称"),
        QStringLiteral("串口"),
        QStringLiteral("波特率"),
        QStringLiteral("当前角度"),
        QStringLiteral("状态"),
        QStringLiteral("操作")
    });
    m_table->setSelectionBehavior(QAbstractItemView::SelectRows);
    m_table->setSelectionMode(QAbstractItemView::SingleSelection);
    m_table->setEditTriggers(QAbstractItemView::NoEditTriggers);
    m_table->setAlternatingRowColors(true);
    m_table->verticalHeader()->setVisible(false);
    m_table->verticalHeader()->setDefaultSectionSize(42);

    QHeaderView *header = m_table->horizontalHeader();
    header->setStretchLastSection(false);
    header->setSectionResizeMode(0, QHeaderView::Stretch);
    header->setSectionResizeMode(1, QHeaderView::Stretch);
    header->setSectionResizeMode(2, QHeaderView::Fixed);
    header->setSectionResizeMode(3, QHeaderView::Fixed);
    header->setSectionResizeMode(4, QHeaderView::Fixed);
    header->setSectionResizeMode(5, QHeaderView::Fixed);
    m_table->setColumnWidth(2, 80);
    m_table->setColumnWidth(3, 88);
    m_table->setColumnWidth(4, 88);
    m_table->setColumnWidth(5, 88);
}

void SerialSettingsDialog::refreshTable()
{
    SerialClientManager *manager = SerialClientManager::instance();

    m_comboTestPort->clear();
    m_table->setRowCount(m_ports.size());
    for (int i = 0; i < m_ports.size(); ++i) {
        const SerialPortEntry &entry = m_ports.at(i);
        m_table->setRowHeight(i, 42);
        m_table->setItem(i, 0, new QTableWidgetItem(entry.name));
        m_table->setItem(i, 1, new QTableWidgetItem(entry.portName));
        m_table->setItem(i, 2, new QTableWidgetItem(QString::number(entry.baudRate)));
        m_table->setItem(i, 3, new QTableWidgetItem(
            QStringLiteral("%1°").arg(AppSettings::instance()->motorCurrentAngle(entry.id), 0, 'f', 3)));

        const bool connected = manager->isConnected(entry.id);
        auto *statusItem = new QTableWidgetItem(manager->connectionStatusText(entry.id));
        statusItem->setForeground(statusColor(connected));
        m_table->setItem(i, 4, statusItem);

        const QString portId = entry.id;
        auto *btn = new QPushButton(actionButtonText(portId), this);
        btn->setMinimumWidth(72);
        btn->setEnabled(!m_readOnly);
        connect(btn, &QPushButton::clicked, this, [this, portId]() {
            togglePortConnection(portId);
        });
        m_table->setCellWidget(i, 5, wrapTableButton(m_table, btn));

        m_comboTestPort->addItem(entry.displayText(), entry.id);
    }

    if (!m_ports.isEmpty()) {
        const int row = qMax(0, currentRow());
        m_table->selectRow(row);
        const int comboIndex = m_comboTestPort->findData(m_ports.at(row).id);
        if (comboIndex >= 0)
            m_comboTestPort->setCurrentIndex(comboIndex);
    }
    refreshMotorCurrentAngleSpin();
    updateMotorFramePreview();
}

int SerialSettingsDialog::rowForPortId(const QString &portId) const
{
    for (int i = 0; i < m_ports.size(); ++i) {
        if (m_ports.at(i).id == portId)
            return i;
    }
    return -1;
}

int SerialSettingsDialog::currentRow() const
{
    const QList<QTableWidgetItem *> selected = m_table->selectedItems();
    if (selected.isEmpty())
        return -1;
    return selected.first()->row();
}

QString SerialSettingsDialog::currentPortId() const
{
    const QString portId = m_comboTestPort->currentData().toString();
    if (!portId.isEmpty())
        return portId;
    const int row = currentRow();
    if (row >= 0 && row < m_ports.size())
        return m_ports.at(row).id;
    return QString();
}

QString SerialSettingsDialog::actionButtonText(const QString &portId) const
{
    return SerialClientManager::instance()->isConnected(portId) ? QStringLiteral("断开")
                                                                  : QStringLiteral("连接");
}

void SerialSettingsDialog::updateConnectionRow(int row)
{
    if (row < 0 || row >= m_ports.size())
        return;

    SerialClientManager *manager = SerialClientManager::instance();
    const SerialPortEntry &entry = m_ports.at(row);
    const bool connected = manager->isConnected(entry.id);

    if (QTableWidgetItem *statusItem = m_table->item(row, 4)) {
        statusItem->setText(manager->connectionStatusText(entry.id));
        statusItem->setForeground(statusColor(connected));
    }

    QWidget *cell = m_table->cellWidget(row, 5);
    if (auto *btn = cell ? cell->findChild<QPushButton *>() : nullptr)
        btn->setText(actionButtonText(entry.id));
}

void SerialSettingsDialog::togglePortConnection(const QString &portId)
{
    SerialClientManager *manager = SerialClientManager::instance();
    if (manager->isConnected(portId))
        manager->disconnectPort(portId);
    else
        manager->connectPort(portId);

    const int row = rowForPortId(portId);
    if (row >= 0)
        m_ports[row].connectionEnabled = manager->isConnected(portId);

    updateConnectionRow(row);
    updateConnectionButtons();
}

void SerialSettingsDialog::updateConnectionButtons()
{
    SerialClientManager *manager = SerialClientManager::instance();
    const int total = m_ports.size();
    const int connected = manager->connectedCount();
    m_btnConnectAll->setEnabled(!m_readOnly && connected < total);
    m_btnDisconnectAll->setEnabled(!m_readOnly && connected > 0);
}

void SerialSettingsDialog::updateMotorFramePreview()
{
    const double target = m_spinAngle->value();
    const double frameAngle = AngleConverter::motorTargetDegrees(target);
    const QByteArray frame = SerialHelper::buildMotorFrame(static_cast<float>(m_spinSpeed->value()),
                                                           frameAngle);
    m_lblLastFrame->setText(QStringLiteral("待发帧(绝对 %1°): %2")
                                .arg(frameAngle, 0, 'f', 3)
                                .arg(SerialHelper::formatFrameHex(frame)));
}

void SerialSettingsDialog::updatePortCurrentAngleCell(int row)
{
    if (row < 0 || row >= m_ports.size())
        return;
    if (QTableWidgetItem *item = m_table->item(row, 3)) {
        const SerialPortEntry &entry = m_ports.at(row);
        item->setText(QStringLiteral("%1°")
                          .arg(AppSettings::instance()->motorCurrentAngle(entry.id), 0, 'f', 3));
    }
}

void SerialSettingsDialog::refreshMotorCurrentAngleSpin()
{
    if (!m_spinCurrentAngle)
        return;
    const QString portId = currentPortId();
    QSignalBlocker blocker(m_spinCurrentAngle);
    if (portId.isEmpty())
        m_spinCurrentAngle->setValue(0.0);
    else
        m_spinCurrentAngle->setValue(AppSettings::instance()->motorCurrentAngle(portId));
}

void SerialSettingsDialog::appendReceiveText(const QString &portLabel, const QByteArray &data)
{
    QString text = QString::fromUtf8(data);
    if (text.contains(QChar::fromLatin1('\0')))
        text = QString::fromLatin1(data.toHex(' '));
    m_editReceive->moveCursor(QTextCursor::End);
    m_editReceive->insertPlainText(QStringLiteral("[%1] %2").arg(portLabel, text));
    m_editReceive->moveCursor(QTextCursor::End);
}

void SerialSettingsDialog::onAddPort()
{
    SerialPortEntry entry = SerialPortEntry::createDefault();
    entry.name = nextPortName();

    SerialPortEditDialog dialog(entry, this);
    if (dialog.exec() != QDialog::Accepted)
        return;

    const SerialPortEntry added = dialog.entry();
    for (const SerialPortEntry &existing : m_ports) {
        if (existing.portName == added.portName) {
            QMessageBox::warning(this, QStringLiteral("添加失败"),
                                 QStringLiteral("串口 %1 已在列表中").arg(added.portName));
            return;
        }
    }

    m_ports.append(added);
    refreshTable();
    m_table->selectRow(m_ports.size() - 1);
}

QString SerialSettingsDialog::nextPortName() const
{
    int n = m_ports.size() + 1;
    while (true) {
        const QString candidate = QStringLiteral("串口%1").arg(n);
        bool exists = false;
        for (const SerialPortEntry &entry : m_ports) {
            if (entry.name == candidate) {
                exists = true;
                break;
            }
        }
        if (!exists)
            return candidate;
        ++n;
    }
}

void SerialSettingsDialog::onEditPort()
{
    const int row = currentRow();
    if (row < 0) {
        QMessageBox::information(this, QStringLiteral("提示"), QStringLiteral("请先选择要编辑的串口"));
        return;
    }

    SerialPortEditDialog dialog(m_ports.at(row), this);
    if (dialog.exec() != QDialog::Accepted)
        return;

    const bool wasConnected = SerialClientManager::instance()->isConnected(m_ports.at(row).id);
    if (wasConnected)
        SerialClientManager::instance()->disconnectPort(m_ports.at(row).id);

    const SerialPortEntry updated = dialog.entry();
    for (int i = 0; i < m_ports.size(); ++i) {
        if (i != row && m_ports.at(i).portName == updated.portName) {
            QMessageBox::warning(this, QStringLiteral("编辑失败"),
                                 QStringLiteral("串口 %1 已在列表中").arg(updated.portName));
            if (wasConnected)
                SerialClientManager::instance()->connectPort(m_ports.at(row).id);
            return;
        }
    }

    m_ports[row] = updated;
    savePorts();
    SerialClientManager::instance()->syncPorts();

    if (m_ports.at(row).connectionEnabled || wasConnected)
        SerialClientManager::instance()->connectPort(m_ports.at(row).id);

    refreshTable();
    m_table->selectRow(row);
}

void SerialSettingsDialog::onRemovePort()
{
    const int row = currentRow();
    if (row < 0) {
        QMessageBox::information(this, QStringLiteral("提示"), QStringLiteral("请先选择要删除的串口"));
        return;
    }
    if (m_ports.size() <= 1) {
        QMessageBox::warning(this, QStringLiteral("删除失败"), QStringLiteral("至少保留一个串口配置"));
        return;
    }

    const SerialPortEntry entry = m_ports.at(row);
    const auto reply = QMessageBox::question(
        this, QStringLiteral("确认删除"),
        QStringLiteral("确定删除串口 \"%1\" 吗？").arg(entry.name));
    if (reply != QMessageBox::Yes)
        return;

    SerialClientManager::instance()->disconnectPort(entry.id);
    m_ports.removeAt(row);

    savePorts();
    SerialClientManager::instance()->syncPorts();
    refreshTable();
}

void SerialSettingsDialog::onConnectAll()
{
    SerialClientManager::instance()->connectAll();
    for (int row = 0; row < m_ports.size(); ++row)
        updateConnectionRow(row);
    updateConnectionButtons();
}

void SerialSettingsDialog::onDisconnectAll()
{
    SerialClientManager::instance()->disconnectAll();
    for (int row = 0; row < m_ports.size(); ++row)
        updateConnectionRow(row);
    updateConnectionButtons();
}

void SerialSettingsDialog::onSendData()
{
    const QString portId = currentPortId();
    if (portId.isEmpty()) {
        QMessageBox::warning(this, QStringLiteral("发送失败"), QStringLiteral("请选择目标串口"));
        return;
    }
    if (!SerialClientManager::instance()->isConnected(portId)) {
        QMessageBox::warning(this, QStringLiteral("发送失败"), QStringLiteral("目标串口未连接"));
        return;
    }

    QString payload = m_editSend->text();
    payload.replace(QStringLiteral("\\n"), QStringLiteral("\n"));
    payload.replace(QStringLiteral("\\r"), QStringLiteral("\r"));
    payload.replace(QStringLiteral("\\t"), QStringLiteral("\t"));

    SerialClient *client = SerialClientManager::instance()->clientForPort(portId);
    QString errorMessage;
    if (!client || !client->sendData(payload.toUtf8(), &errorMessage)) {
        QMessageBox::warning(this, QStringLiteral("发送失败"), errorMessage);
        return;
    }
}

void SerialSettingsDialog::onSendMotorCommand()
{
    const QString portId = currentPortId();
    if (portId.isEmpty()) {
        QMessageBox::warning(this, QStringLiteral("发送失败"), QStringLiteral("请选择目标串口"));
        return;
    }
    if (!SerialClientManager::instance()->isConnected(portId)) {
        QMessageBox::warning(this, QStringLiteral("发送失败"), QStringLiteral("目标串口未连接"));
        return;
    }

    const float speed = static_cast<float>(m_spinSpeed->value());
    const double targetAngle = AngleConverter::motorTargetDegrees(m_spinAngle->value());
    const double currentBefore = AppSettings::instance()->motorCurrentAngle(portId);

    QString errorMessage;
    if (!AppSettings::instance()->moveMotorToTarget(portId, speed, targetAngle, &errorMessage)) {
        QMessageBox::warning(this, QStringLiteral("发送失败"), errorMessage);
        return;
    }

    refreshMotorCurrentAngleSpin();
    updateMotorFramePreview();

    const double frameAngle = targetAngle;
    const QString frameHex = SerialHelper::formatFrameHex(
        SerialHelper::buildMotorFrame(speed, frameAngle));
    m_lblLastFrame->setText(QStringLiteral("已发送绝对 %1°: %2").arg(frameAngle, 0, 'f', 3).arg(frameHex));
    const SerialPortEntry entry = AppSettings::instance()->serialPortById(portId);
    const double currentAfter = AppSettings::instance()->motorCurrentAngle(portId);
    m_editReceive->moveCursor(QTextCursor::End);
    m_editReceive->insertPlainText(
        QStringLiteral("[发送 %1] 当前=%2° → %3°，转完当前=%4° 帧内绝对=%5° 速度=%6%\n")
            .arg(entry.name.isEmpty() ? entry.portName : entry.name)
            .arg(currentBefore, 0, 'f', 3)
            .arg(targetAngle, 0, 'f', 3)
            .arg(currentAfter, 0, 'f', 3)
            .arg(frameAngle, 0, 'f', 3)
            .arg(speed));
    m_editReceive->moveCursor(QTextCursor::End);
}

void SerialSettingsDialog::onResetMotorCurrentAngle()
{
    const QString portId = currentPortId();
    if (portId.isEmpty()) {
        QMessageBox::warning(this, QStringLiteral("提示"), QStringLiteral("请选择目标串口"));
        return;
    }
    AppSettings::instance()->setMotorCurrentAngle(portId, 0.0);
    refreshMotorCurrentAngleSpin();
    updateMotorFramePreview();
}

void SerialSettingsDialog::onClearReceive()
{
    m_editReceive->clear();
}

void SerialSettingsDialog::onPortConnectionChanged(const QString &portId, bool /*connected*/)
{
    updateConnectionRow(rowForPortId(portId));
    updateConnectionButtons();
}

void SerialSettingsDialog::onPortDataReceived(const QString &portId, const QByteArray &data)
{
    const SerialPortEntry entry = AppSettings::instance()->serialPortById(portId);
    appendReceiveText(entry.name.isEmpty() ? entry.portName : entry.name, data);
}

void SerialSettingsDialog::onTableSelectionChanged()
{
    const int row = currentRow();
    if (row < 0)
        return;
    const int comboIndex = m_comboTestPort->findData(m_ports.at(row).id);
    if (comboIndex >= 0)
        m_comboTestPort->setCurrentIndex(comboIndex);
    refreshMotorCurrentAngleSpin();
    updateMotorFramePreview();
}
