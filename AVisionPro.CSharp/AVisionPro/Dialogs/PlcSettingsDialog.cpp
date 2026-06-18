#include "PlcSettingsDialog.h"
#include "PlcVariableEditDialog.h"
#include "PlcFlowTriggerDialog.h"
#include "PlcClient/PlcClient.h"
#include "PlcClient/PlcFlowTriggerMonitor.h"
#include "Settings/AppSettings.h"

#include <QDialogButtonBox>
#include <QFormLayout>
#include <QGroupBox>
#include <QHBoxLayout>
#include <QHeaderView>
#include <QLabel>
#include <QLineEdit>
#include <QMessageBox>
#include <QPushButton>
#include <QSpinBox>
#include <QStyle>
#include <QTableWidget>
#include <QVBoxLayout>

PlcSettingsDialog::PlcSettingsDialog(bool readOnly, QWidget *parent)
    : QDialog(parent)
    , m_readOnly(readOnly)
    , m_connectionEnabled(false)
{
    setWindowTitle(QStringLiteral("PLC 通信设置"));
    setModal(true);
    resize(860, 560);

    m_editIp = new QLineEdit(this);
    m_spinRack = new QSpinBox(this);
    m_spinRack->setRange(0, 7);
    m_spinSlot = new QSpinBox(this);
    m_spinSlot->setRange(0, 31);
    m_spinPollInterval = new QSpinBox(this);
    m_spinPollInterval->setRange(100, 60000);
    m_spinPollInterval->setSuffix(QStringLiteral(" ms"));
    m_btnConnectionToggle = new QPushButton(this);
    m_btnConnectionToggle->setObjectName(QStringLiteral("btnPlcConnectionToggle"));
    m_btnConnectionToggle->setCheckable(true);
    m_btnConnectionToggle->setMinimumWidth(140);
    connect(m_btnConnectionToggle, &QPushButton::toggled, this, &PlcSettingsDialog::onConnectionToggled);

    m_lblStatus = new QLabel(QStringLiteral("未连接"), this);
    m_lblStatus->setObjectName(QStringLiteral("lblPlcStatus"));

    auto *connToggleRow = new QHBoxLayout;
    connToggleRow->addWidget(new QLabel(QStringLiteral("PLC 连接:"), this));
    connToggleRow->addWidget(m_btnConnectionToggle);
    connToggleRow->addWidget(m_lblStatus);
    connToggleRow->addStretch();

    auto *connForm = new QFormLayout;
    connForm->addRow(QStringLiteral("PLC IP 地址:"), m_editIp);
    connForm->addRow(QStringLiteral("机架号 (Rack):"), m_spinRack);
    connForm->addRow(QStringLiteral("槽位号 (Slot):"), m_spinSlot);
    connForm->addRow(QStringLiteral("轮询间隔:"), m_spinPollInterval);

    auto *connHint = new QLabel(
        QStringLiteral("开启连接后按轮询间隔检测触发变量；状态会保存，下次启动自动恢复"), this);
    connHint->setStyleSheet(QStringLiteral("color: #8a9aaa; font-size: 12px;"));

    auto *connGroup = new QGroupBox(QStringLiteral("连接参数"), this);
    auto *connLayout = new QVBoxLayout(connGroup);
    connLayout->addLayout(connToggleRow);
    connLayout->addLayout(connForm);
    connLayout->addWidget(connHint);

    m_table = new QTableWidget(this);
    m_table->setColumnCount(7);
    m_table->setHorizontalHeaderLabels({
        QStringLiteral("变量名"),
        QStringLiteral("DB"),
        QStringLiteral("偏移"),
        QStringLiteral("长度"),
        QStringLiteral("类型"),
        QStringLiteral("地址"),
        QStringLiteral("当前值")
    });
    m_table->horizontalHeader()->setStretchLastSection(true);
    m_table->horizontalHeader()->setSectionResizeMode(0, QHeaderView::Stretch);
    m_table->horizontalHeader()->setSectionResizeMode(5, QHeaderView::Stretch);
    m_table->setSelectionBehavior(QAbstractItemView::SelectRows);
    m_table->setSelectionMode(QAbstractItemView::SingleSelection);
    m_table->setEditTriggers(QAbstractItemView::NoEditTriggers);
    m_table->setAlternatingRowColors(true);

    auto *btnAdd = new QPushButton(QStringLiteral("添加"), this);
    auto *btnEdit = new QPushButton(QStringLiteral("编辑"), this);
    auto *btnRemove = new QPushButton(QStringLiteral("删除"), this);
    auto *btnRead = new QPushButton(QStringLiteral("读取"), this);
    auto *btnWrite = new QPushButton(QStringLiteral("写入"), this);
    auto *btnReadAll = new QPushButton(QStringLiteral("全部读取"), this);
    auto *btnFlowTriggers = new QPushButton(QStringLiteral("触发流程..."), this);
    connect(btnAdd, &QPushButton::clicked, this, &PlcSettingsDialog::onAddVariable);
    connect(btnEdit, &QPushButton::clicked, this, &PlcSettingsDialog::onEditVariable);
    connect(btnRemove, &QPushButton::clicked, this, &PlcSettingsDialog::onRemoveVariable);
    connect(btnRead, &QPushButton::clicked, this, &PlcSettingsDialog::onReadSelected);
    connect(btnWrite, &QPushButton::clicked, this, &PlcSettingsDialog::onWriteSelected);
    connect(btnReadAll, &QPushButton::clicked, this, &PlcSettingsDialog::onReadAll);
    connect(btnFlowTriggers, &QPushButton::clicked, this, &PlcSettingsDialog::onFlowTriggers);

    m_editWriteValue = new QLineEdit(this);
    m_editWriteValue->setPlaceholderText(QStringLiteral("写入值 (Bool: 0/1, String: 文本)"));

    auto *varBtnRow = new QHBoxLayout;
    varBtnRow->addWidget(btnAdd);
    varBtnRow->addWidget(btnEdit);
    varBtnRow->addWidget(btnRemove);
    varBtnRow->addSpacing(12);
    varBtnRow->addWidget(btnRead);
    varBtnRow->addWidget(btnWrite);
    varBtnRow->addWidget(btnReadAll);
    varBtnRow->addWidget(btnFlowTriggers);
    varBtnRow->addStretch();
    varBtnRow->addWidget(new QLabel(QStringLiteral("写入值:"), this));
    varBtnRow->addWidget(m_editWriteValue);

    auto *varGroup = new QGroupBox(QStringLiteral("变量地址表"), this);
    auto *varLayout = new QVBoxLayout(varGroup);
    varLayout->addWidget(m_table, 1);
    varLayout->addLayout(varBtnRow);

    auto *buttonBox = new QDialogButtonBox(QDialogButtonBox::Save | QDialogButtonBox::Cancel, this);
    connect(buttonBox, &QDialogButtonBox::accepted, this, [this]() {
        if (m_readOnly) {
            reject();
            return;
        }
        saveSettings();
        accept();
    });
    connect(buttonBox, &QDialogButtonBox::rejected, this, &QDialog::reject);

    if (m_readOnly) {
        buttonBox->button(QDialogButtonBox::Save)->setText(QStringLiteral("关闭"));
        m_editIp->setReadOnly(true);
        m_spinRack->setReadOnly(true);
        m_spinSlot->setReadOnly(true);
        m_spinPollInterval->setReadOnly(true);
        m_btnConnectionToggle->setEnabled(false);
        btnAdd->setEnabled(false);
        btnEdit->setEnabled(false);
        btnRemove->setEnabled(false);
        btnWrite->setEnabled(false);
        btnFlowTriggers->setEnabled(false);
        m_editWriteValue->setReadOnly(true);
    }

    connect(PlcClient::instance(), &PlcClient::connectionChanged, this, &PlcSettingsDialog::onPlcConnectionChanged);

    auto *mainLayout = new QVBoxLayout(this);
    mainLayout->addWidget(connGroup);
    mainLayout->addWidget(varGroup, 1);
    mainLayout->addWidget(buttonBox);

    loadSettings();
    refreshVariableTable();

    m_btnConnectionToggle->blockSignals(true);
    m_btnConnectionToggle->setChecked(m_connectionEnabled);
    m_btnConnectionToggle->blockSignals(false);
    updateConnectionToggleUi();
    updateConnectionUi();

    if (m_connectionEnabled && !PlcClient::instance()->isConnected())
        connectPlc();
}

void PlcSettingsDialog::loadSettings()
{
    const AppSettings *settings = AppSettings::instance();
    m_editIp->setText(settings->plcIp());
    m_spinRack->setValue(settings->plcRack());
    m_spinSlot->setValue(settings->plcSlot());
    m_spinPollInterval->setValue(settings->plcPollIntervalMs());
    m_variables = settings->plcVariables();
    m_connectionEnabled = settings->plcConnectionEnabled();
}

void PlcSettingsDialog::saveSettings()
{
    AppSettings *settings = AppSettings::instance();
    settings->setPlcIp(m_editIp->text().trimmed());
    settings->setPlcRack(m_spinRack->value());
    settings->setPlcSlot(m_spinSlot->value());
    settings->setPlcPollIntervalMs(m_spinPollInterval->value());
    settings->setPlcVariables(m_variables);
    settings->setPlcConnectionEnabled(m_connectionEnabled);
    settings->save();
    if (m_connectionEnabled)
        connectPlc();
    else if (PlcClient::instance()->isConnected())
        PlcClient::instance()->disconnectFromPlc();
}

void PlcSettingsDialog::refreshVariableTable()
{
    m_table->setRowCount(m_variables.size());
    for (int i = 0; i < m_variables.size(); ++i) {
        const PlcVariableEntry &entry = m_variables.at(i);
        m_table->setItem(i, 0, new QTableWidgetItem(entry.name));
        m_table->setItem(i, 1, new QTableWidgetItem(QString::number(entry.dbNumber)));
        m_table->setItem(i, 2, new QTableWidgetItem(QString::number(entry.offset)));
        m_table->setItem(i, 3, new QTableWidgetItem(QString::number(entry.byteSize)));
        m_table->setItem(i, 4, new QTableWidgetItem(plcDataTypeDisplayName(entry.dataType)));
        m_table->setItem(i, 5, new QTableWidgetItem(entry.addressText()));
        m_table->setItem(i, 6, new QTableWidgetItem(m_valueCache.value(entry.id)));
    }
}

void PlcSettingsDialog::updateConnectionUi()
{
    const bool connected = PlcClient::instance()->isConnected();
    if (connected) {
        m_lblStatus->setText(QStringLiteral("已连接 %1").arg(PlcClient::instance()->connectedIp()));
        m_lblStatus->setProperty("status", QStringLiteral("connected"));
    } else {
        m_lblStatus->setText(QStringLiteral("未连接"));
        m_lblStatus->setProperty("status", QStringLiteral("disconnected"));
    }
    m_lblStatus->style()->unpolish(m_lblStatus);
    m_lblStatus->style()->polish(m_lblStatus);
}

int PlcSettingsDialog::currentVariableRow() const
{
    const QList<QTableWidgetItem *> selected = m_table->selectedItems();
    if (selected.isEmpty())
        return -1;
    return selected.first()->row();
}

void PlcSettingsDialog::setVariableValue(const QString &id, const QString &value)
{
    m_valueCache[id] = value;
    for (int i = 0; i < m_variables.size(); ++i) {
        if (m_variables.at(i).id == id) {
            m_table->item(i, 6)->setText(value);
            break;
        }
    }
}

void PlcSettingsDialog::connectPlc()
{
    const QString ip = m_editIp->text().trimmed();
    if (ip.isEmpty()) {
        QMessageBox::warning(this, QStringLiteral("连接错误"), QStringLiteral("请填写 PLC IP 地址"));
        return;
    }

    QString errorMessage;
    if (!PlcClient::instance()->connectToPlc(ip, m_spinRack->value(), m_spinSlot->value(), &errorMessage)) {
        QMessageBox::warning(this, QStringLiteral("连接失败"), errorMessage);
        updateConnectionUi();
        return;
    }
    updateConnectionUi();
}

void PlcSettingsDialog::updateConnectionToggleUi()
{
    if (m_connectionEnabled)
        m_btnConnectionToggle->setText(QStringLiteral("连接已开启"));
    else
        m_btnConnectionToggle->setText(QStringLiteral("连接已关闭"));
}

void PlcSettingsDialog::onConnectionToggled(bool enabled)
{
    if (m_readOnly)
        return;

    m_connectionEnabled = enabled;
    AppSettings::instance()->setPlcIp(m_editIp->text().trimmed());
    AppSettings::instance()->setPlcRack(m_spinRack->value());
    AppSettings::instance()->setPlcSlot(m_spinSlot->value());
    AppSettings::instance()->setPlcConnectionEnabled(enabled);
    AppSettings::instance()->save();
    updateConnectionToggleUi();

    if (enabled)
        connectPlc();
    else
        PlcClient::instance()->disconnectFromPlc();

    updateConnectionUi();
}

void PlcSettingsDialog::onAddVariable()
{
    PlcVariableEntry entry;
    PlcVariableEditDialog dialog(entry, AppSettings::instance()->plcDbNumber(), this);
    if (dialog.exec() != QDialog::Accepted)
        return;
    m_variables.append(dialog.entry());
    refreshVariableTable();
    m_table->selectRow(m_variables.size() - 1);
}

void PlcSettingsDialog::onEditVariable()
{
    const int row = currentVariableRow();
    if (row < 0) {
        QMessageBox::information(this, QStringLiteral("提示"), QStringLiteral("请先选择要编辑的变量"));
        return;
    }

    PlcVariableEditDialog dialog(m_variables.at(row), AppSettings::instance()->plcDbNumber(), this);
    if (dialog.exec() != QDialog::Accepted)
        return;
    m_variables[row] = dialog.entry();
    refreshVariableTable();
    m_table->selectRow(row);
}

void PlcSettingsDialog::onRemoveVariable()
{
    const int row = currentVariableRow();
    if (row < 0) {
        QMessageBox::information(this, QStringLiteral("提示"), QStringLiteral("请先选择要删除的变量"));
        return;
    }

    const PlcVariableEntry entry = m_variables.at(row);
    const auto reply = QMessageBox::question(
        this, QStringLiteral("确认删除"),
        QStringLiteral("确定删除变量 \"%1\" 吗？").arg(entry.name));
    if (reply != QMessageBox::Yes)
        return;

    m_valueCache.remove(entry.id);
    m_variables.removeAt(row);
    refreshVariableTable();
}

void PlcSettingsDialog::onReadSelected()
{
    const int row = currentVariableRow();
    if (row < 0) {
        QMessageBox::information(this, QStringLiteral("提示"), QStringLiteral("请先选择要读取的变量"));
        return;
    }

    const PlcVariableEntry entry = m_variables.at(row);
    QString value;
    QString errorMessage;
    if (!PlcClient::instance()->readVariable(entry, &value, &errorMessage)) {
        QMessageBox::warning(this, QStringLiteral("读取失败"), errorMessage);
        return;
    }

    setVariableValue(entry.id, value);
    m_editWriteValue->setText(value);
}

void PlcSettingsDialog::onWriteSelected()
{
    if (m_readOnly)
        return;

    const int row = currentVariableRow();
    if (row < 0) {
        QMessageBox::information(this, QStringLiteral("提示"), QStringLiteral("请先选择要写入的变量"));
        return;
    }

    const PlcVariableEntry entry = m_variables.at(row);
    const QString value = m_editWriteValue->text();
    QString errorMessage;
    if (!PlcClient::instance()->writeVariable(entry, value, &errorMessage)) {
        QMessageBox::warning(this, QStringLiteral("写入失败"), errorMessage);
        return;
    }

    setVariableValue(entry.id, value);
    QMessageBox::information(this, QStringLiteral("写入成功"),
                             QStringLiteral("变量 %1 已写入").arg(entry.name));
}

void PlcSettingsDialog::onReadAll()
{
    if (!PlcClient::instance()->isConnected()) {
        QMessageBox::warning(this, QStringLiteral("读取失败"), QStringLiteral("PLC 未连接"));
        return;
    }

    int successCount = 0;
    for (const PlcVariableEntry &entry : m_variables) {
        QString value;
        if (PlcClient::instance()->readVariable(entry, &value, nullptr)) {
            setVariableValue(entry.id, value);
            ++successCount;
        }
    }

    QMessageBox::information(this, QStringLiteral("读取完成"),
                             QStringLiteral("成功读取 %1 / %2 个变量").arg(successCount).arg(m_variables.size()));
}

void PlcSettingsDialog::onPlcConnectionChanged(bool /*connected*/)
{
    updateConnectionUi();
}

void PlcSettingsDialog::onFlowTriggers()
{
    PlcFlowTriggerDialog dialog(m_variables, AppSettings::instance()->plcFlowTriggers(), m_readOnly, this);
    if (dialog.exec() != QDialog::Accepted)
        return;
    if (m_readOnly)
        return;

    AppSettings::instance()->setPlcFlowTriggers(dialog.triggers());
    AppSettings::instance()->save();
    PlcFlowTriggerMonitor::instance()->start();
}
