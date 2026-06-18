#include "PlcFlowTriggerEditDialog.h"

#include <QCheckBox>
#include <QComboBox>
#include <QDialogButtonBox>
#include <QFormLayout>
#include <QLabel>
#include <QLineEdit>
#include <QMessageBox>
#include <QVBoxLayout>

PlcFlowTriggerEditDialog::PlcFlowTriggerEditDialog(const PlcFlowTriggerEntry &entry,
                                                   const QVector<PlcVariableEntry> &variables,
                                                   const QVector<FlowMeta> &flows,
                                                   QWidget *parent)
    : QDialog(parent)
    , m_entry(entry)
{
    setWindowTitle(entry.id.isEmpty() ? QStringLiteral("添加触发规则")
                                      : QStringLiteral("编辑触发规则"));
    setModal(true);
    resize(420, 260);

    m_comboVariable = new QComboBox(this);
    for (const PlcVariableEntry &var : variables)
        m_comboVariable->addItem(var.name, var.id);
    if (!entry.variableId.isEmpty()) {
        const int index = m_comboVariable->findData(entry.variableId);
        if (index >= 0)
            m_comboVariable->setCurrentIndex(index);
    }

    m_editFrom = new QLineEdit(entry.fromValue, this);
    m_editTo = new QLineEdit(entry.toValue, this);

    m_comboFlow = new QComboBox(this);
    for (const FlowMeta &flow : flows)
        m_comboFlow->addItem(flow.name, flow.id);
    if (!entry.flowId.isEmpty()) {
        const int index = m_comboFlow->findData(entry.flowId);
        if (index >= 0)
            m_comboFlow->setCurrentIndex(index);
    }

    m_checkEnabled = new QCheckBox(QStringLiteral("启用此触发规则"), this);
    m_checkEnabled->setChecked(entry.enabled);

    auto *formLayout = new QFormLayout;
    formLayout->addRow(QStringLiteral("PLC 变量:"), m_comboVariable);
    formLayout->addRow(QStringLiteral("从:"), m_editFrom);
    formLayout->addRow(QStringLiteral("到:"), m_editTo);
    formLayout->addRow(QStringLiteral("触发流程:"), m_comboFlow);
    formLayout->addRow(QString(), m_checkEnabled);

    auto *hint = new QLabel(QStringLiteral("按 PLC 轮询间隔检测变量；当值由「从」变为「到」时执行所选流程（首次轮询仅记录基准值，不触发）"), this);
    hint->setWordWrap(true);
    hint->setStyleSheet(QStringLiteral("color: #8a9aaa; font-size: 12px;"));

    auto *buttonBox = new QDialogButtonBox(QDialogButtonBox::Ok | QDialogButtonBox::Cancel, this);
    connect(buttonBox, &QDialogButtonBox::accepted, this, [this, variables, flows]() {
        if (m_comboVariable->currentIndex() < 0) {
            QMessageBox::warning(this, QStringLiteral("参数错误"), QStringLiteral("请选择 PLC 变量"));
            return;
        }
        if (m_editFrom->text().trimmed().isEmpty() || m_editTo->text().trimmed().isEmpty()) {
            QMessageBox::warning(this, QStringLiteral("参数错误"), QStringLiteral("请填写触发前后的值"));
            return;
        }
        if (m_editFrom->text().trimmed() == m_editTo->text().trimmed()) {
            QMessageBox::warning(this, QStringLiteral("参数错误"), QStringLiteral("「从」和「到」不能相同，否则无法检测变化"));
            return;
        }
        if (m_comboFlow->currentIndex() < 0) {
            QMessageBox::warning(this, QStringLiteral("参数错误"), QStringLiteral("请选择要触发的流程"));
            return;
        }
        Q_UNUSED(variables)
        Q_UNUSED(flows)
        accept();
    });
    connect(buttonBox, &QDialogButtonBox::rejected, this, &QDialog::reject);

    auto *mainLayout = new QVBoxLayout(this);
    mainLayout->addLayout(formLayout);
    mainLayout->addWidget(hint);
    mainLayout->addWidget(buttonBox);
}

PlcFlowTriggerEntry PlcFlowTriggerEditDialog::entry() const
{
    PlcFlowTriggerEntry result = m_entry;
    result.variableId = m_comboVariable->currentData().toString();
    result.fromValue = m_editFrom->text().trimmed();
    result.toValue = m_editTo->text().trimmed();
    result.flowId = m_comboFlow->currentData().toString();
    result.enabled = m_checkEnabled->isChecked();
    return result;
}
