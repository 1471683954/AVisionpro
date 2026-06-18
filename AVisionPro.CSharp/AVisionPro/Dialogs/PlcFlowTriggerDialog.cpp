#include "PlcFlowTriggerDialog.h"
#include "PlcFlowTriggerEditDialog.h"
#include "Settings/FlowStore.h"

#include <QDialogButtonBox>
#include <QHBoxLayout>
#include <QHeaderView>
#include <QMessageBox>
#include <QPushButton>
#include <QTableWidget>
#include <QTableWidgetItem>
#include <QVBoxLayout>

PlcFlowTriggerDialog::PlcFlowTriggerDialog(const QVector<PlcVariableEntry> &variables,
                                           const QVector<PlcFlowTriggerEntry> &triggers,
                                           bool readOnly,
                                           QWidget *parent)
    : QDialog(parent)
    , m_readOnly(readOnly)
    , m_variables(variables)
    , m_triggers(triggers)
{
    setWindowTitle(QStringLiteral("触发流程"));
    setModal(true);
    resize(720, 420);

    m_table = new QTableWidget(this);
    m_table->setColumnCount(4);
    m_table->setHorizontalHeaderLabels({
        QStringLiteral("PLC 变量"),
        QStringLiteral("触发条件"),
        QStringLiteral("流程"),
        QStringLiteral("启用")
    });
    m_table->horizontalHeader()->setStretchLastSection(false);
    m_table->horizontalHeader()->setSectionResizeMode(0, QHeaderView::Stretch);
    m_table->horizontalHeader()->setSectionResizeMode(1, QHeaderView::ResizeToContents);
    m_table->horizontalHeader()->setSectionResizeMode(2, QHeaderView::Stretch);
    m_table->horizontalHeader()->setSectionResizeMode(3, QHeaderView::ResizeToContents);
    m_table->setSelectionBehavior(QAbstractItemView::SelectRows);
    m_table->setSelectionMode(QAbstractItemView::SingleSelection);
    m_table->setEditTriggers(QAbstractItemView::NoEditTriggers);
    m_table->setAlternatingRowColors(true);

    auto *btnAdd = new QPushButton(QStringLiteral("添加"), this);
    auto *btnEdit = new QPushButton(QStringLiteral("编辑"), this);
    auto *btnRemove = new QPushButton(QStringLiteral("删除"), this);
    connect(btnAdd, &QPushButton::clicked, this, &PlcFlowTriggerDialog::onAddTrigger);
    connect(btnEdit, &QPushButton::clicked, this, &PlcFlowTriggerDialog::onEditTrigger);
    connect(btnRemove, &QPushButton::clicked, this, &PlcFlowTriggerDialog::onRemoveTrigger);

    auto *btnRow = new QHBoxLayout;
    btnRow->addWidget(btnAdd);
    btnRow->addWidget(btnEdit);
    btnRow->addWidget(btnRemove);
    btnRow->addStretch();

    auto *buttonBox = new QDialogButtonBox(QDialogButtonBox::Save | QDialogButtonBox::Cancel, this);
    connect(buttonBox, &QDialogButtonBox::accepted, this, &QDialog::accept);
    connect(buttonBox, &QDialogButtonBox::rejected, this, &QDialog::reject);

    if (m_readOnly) {
        buttonBox->button(QDialogButtonBox::Save)->setText(QStringLiteral("关闭"));
        btnAdd->setEnabled(false);
        btnEdit->setEnabled(false);
        btnRemove->setEnabled(false);
    }

    auto *mainLayout = new QVBoxLayout(this);
    mainLayout->addWidget(m_table, 1);
    mainLayout->addLayout(btnRow);
    mainLayout->addWidget(buttonBox);

    refreshTable();
}

QVector<PlcFlowTriggerEntry> PlcFlowTriggerDialog::triggers() const
{
    return m_triggers;
}

QString PlcFlowTriggerDialog::variableNameById(const QString &id) const
{
    for (const PlcVariableEntry &entry : m_variables) {
        if (entry.id == id)
            return entry.name;
    }
    return QStringLiteral("(已删除)");
}

void PlcFlowTriggerDialog::refreshTable()
{
    m_table->setRowCount(m_triggers.size());
    for (int i = 0; i < m_triggers.size(); ++i) {
        const PlcFlowTriggerEntry &trigger = m_triggers.at(i);
        m_table->setItem(i, 0, new QTableWidgetItem(variableNameById(trigger.variableId)));
        m_table->setItem(i, 1, new QTableWidgetItem(trigger.conditionText()));
        m_table->setItem(i, 2, new QTableWidgetItem(FlowStore::flowNameById(trigger.flowId)));
        m_table->setItem(i, 3, new QTableWidgetItem(trigger.enabled ? QStringLiteral("是") : QStringLiteral("否")));
    }
}

int PlcFlowTriggerDialog::currentRow() const
{
    const QList<QTableWidgetItem *> selected = m_table->selectedItems();
    if (selected.isEmpty())
        return -1;
    return selected.first()->row();
}

void PlcFlowTriggerDialog::onAddTrigger()
{
    if (m_variables.isEmpty()) {
        QMessageBox::warning(this, QStringLiteral("无法添加"), QStringLiteral("请先在变量地址表中添加 PLC 变量"));
        return;
    }

    const QVector<FlowMeta> flows = FlowStore::loadFlows();
    if (flows.isEmpty()) {
        QMessageBox::warning(this, QStringLiteral("无法添加"), QStringLiteral("请先在 设置 → 流程设置 中创建流程"));
        return;
    }

    PlcFlowTriggerEntry entry = PlcFlowTriggerEntry::createNew();
    entry.variableId = m_variables.first().id;
    entry.flowId = flows.first().id;

    PlcFlowTriggerEditDialog dialog(entry, m_variables, flows, this);
    if (dialog.exec() != QDialog::Accepted)
        return;

    m_triggers.append(dialog.entry());
    refreshTable();
    m_table->selectRow(m_triggers.size() - 1);
}

void PlcFlowTriggerDialog::onEditTrigger()
{
    const int row = currentRow();
    if (row < 0) {
        QMessageBox::information(this, QStringLiteral("提示"), QStringLiteral("请先选择要编辑的触发规则"));
        return;
    }

    const QVector<FlowMeta> flows = FlowStore::loadFlows();
    if (flows.isEmpty()) {
        QMessageBox::warning(this, QStringLiteral("无法编辑"), QStringLiteral("请先在 设置 → 流程设置 中创建流程"));
        return;
    }

    PlcFlowTriggerEditDialog dialog(m_triggers.at(row), m_variables, flows, this);
    if (dialog.exec() != QDialog::Accepted)
        return;

    m_triggers[row] = dialog.entry();
    refreshTable();
    m_table->selectRow(row);
}

void PlcFlowTriggerDialog::onRemoveTrigger()
{
    const int row = currentRow();
    if (row < 0) {
        QMessageBox::information(this, QStringLiteral("提示"), QStringLiteral("请先选择要删除的触发规则"));
        return;
    }

    const auto reply = QMessageBox::question(this, QStringLiteral("确认删除"),
                                             QStringLiteral("确定删除该触发规则吗？"));
    if (reply != QMessageBox::Yes)
        return;

    m_triggers.removeAt(row);
    refreshTable();
}
