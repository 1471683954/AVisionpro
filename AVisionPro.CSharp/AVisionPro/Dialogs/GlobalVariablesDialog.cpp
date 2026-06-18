#include "GlobalVariablesDialog.h"
#include "GlobalVariableEditDialog.h"
#include "Settings/AppSettings.h"
#include "Settings/AppSettingsSignals.h"

#include <QDialogButtonBox>
#include <QGroupBox>
#include <QHBoxLayout>
#include <QHeaderView>
#include <QInputDialog>
#include <QLabel>
#include <QLineEdit>
#include <QListWidget>
#include <QMessageBox>
#include <QPushButton>
#include <QSplitter>
#include <QTableWidget>
#include <QTableWidgetItem>
#include <QVBoxLayout>

namespace {

const char *kDefaultGroupId = "default-global-group";

GlobalVariableGroup makeDefaultGroup()
{
    GlobalVariableGroup group;
    group.id = QString::fromLatin1(kDefaultGroupId);
    group.name = QStringLiteral("默认分组");
    return group;
}

} // namespace

GlobalVariablesDialog::GlobalVariablesDialog(bool readOnly, QWidget *parent)
    : QDialog(parent)
    , m_readOnly(readOnly)
{
    setWindowTitle(QStringLiteral("全局变量"));
    setModal(true);
    resize(960, 620);

    auto *groupBox = new QGroupBox(QStringLiteral("分组"), this);
    m_groupList = new QListWidget(groupBox);
    auto *btnAddGroup = new QPushButton(QStringLiteral("添加"), groupBox);
    auto *btnRenameGroup = new QPushButton(QStringLiteral("重命名"), groupBox);
    auto *btnRemoveGroup = new QPushButton(QStringLiteral("删除"), groupBox);
    connect(btnAddGroup, &QPushButton::clicked, this, &GlobalVariablesDialog::onAddGroup);
    connect(btnRenameGroup, &QPushButton::clicked, this, &GlobalVariablesDialog::onRenameGroup);
    connect(btnRemoveGroup, &QPushButton::clicked, this, &GlobalVariablesDialog::onRemoveGroup);
    connect(m_groupList, &QListWidget::currentRowChanged, this, &GlobalVariablesDialog::onGroupSelectionChanged);

    auto *groupBtnRow = new QHBoxLayout;
    groupBtnRow->addWidget(btnAddGroup);
    groupBtnRow->addWidget(btnRenameGroup);
    groupBtnRow->addWidget(btnRemoveGroup);

    auto *groupLayout = new QVBoxLayout(groupBox);
    groupLayout->addWidget(m_groupList, 1);
    groupLayout->addLayout(groupBtnRow);
    groupBox->setMinimumWidth(200);
    groupBox->setMaximumWidth(260);

    m_editSearch = new QLineEdit(this);
    m_editSearch->setPlaceholderText(QStringLiteral("搜索变量名..."));
    connect(m_editSearch, &QLineEdit::textChanged, this, &GlobalVariablesDialog::onSearchChanged);

    m_table = new QTableWidget(this);
    m_table->setColumnCount(4);
    m_table->setHorizontalHeaderLabels({
        QStringLiteral("变量名"),
        QStringLiteral("类型"),
        QStringLiteral("当前值"),
        QStringLiteral("备注")
    });
    m_table->horizontalHeader()->setStretchLastSection(true);
    m_table->horizontalHeader()->setSectionResizeMode(0, QHeaderView::Stretch);
    m_table->horizontalHeader()->setSectionResizeMode(2, QHeaderView::ResizeToContents);
    m_table->setSelectionBehavior(QAbstractItemView::SelectRows);
    m_table->setSelectionMode(QAbstractItemView::SingleSelection);
    m_table->setEditTriggers(QAbstractItemView::NoEditTriggers);
    m_table->setAlternatingRowColors(true);

    auto *btnAddVar = new QPushButton(QStringLiteral("添加"), this);
    auto *btnEditVar = new QPushButton(QStringLiteral("编辑"), this);
    auto *btnRemoveVar = new QPushButton(QStringLiteral("删除"), this);
    auto *btnApplyValue = new QPushButton(QStringLiteral("写入值"), this);
    connect(btnAddVar, &QPushButton::clicked, this, &GlobalVariablesDialog::onAddVariable);
    connect(btnEditVar, &QPushButton::clicked, this, &GlobalVariablesDialog::onEditVariable);
    connect(btnRemoveVar, &QPushButton::clicked, this, &GlobalVariablesDialog::onRemoveVariable);
    connect(m_table, &QTableWidget::itemSelectionChanged, this, [this]() {
        const int index = variableRowToIndex(m_table->currentRow());
        if (index < 0) {
            m_editValue->clear();
            return;
        }
        m_editValue->setText(m_variables.at(index).value);
    });

    m_editValue = new QLineEdit(this);
    m_editValue->setPlaceholderText(QStringLiteral("修改变量值后点击「写入值」"));

    auto *varBtnRow = new QHBoxLayout;
    varBtnRow->addWidget(btnAddVar);
    varBtnRow->addWidget(btnEditVar);
    varBtnRow->addWidget(btnRemoveVar);
    varBtnRow->addSpacing(12);
    varBtnRow->addWidget(new QLabel(QStringLiteral("写入值:"), this));
    varBtnRow->addWidget(m_editValue, 1);
    varBtnRow->addWidget(btnApplyValue);

    auto *varPanel = new QWidget(this);
    auto *varLayout = new QVBoxLayout(varPanel);
    varLayout->setContentsMargins(0, 0, 0, 0);
    varLayout->addWidget(m_editSearch);
    varLayout->addWidget(m_table, 1);
    varLayout->addLayout(varBtnRow);

    auto *splitter = new QSplitter(Qt::Horizontal, this);
    splitter->addWidget(groupBox);
    splitter->addWidget(varPanel);
    splitter->setStretchFactor(0, 0);
    splitter->setStretchFactor(1, 1);

    auto *hint = new QLabel(
        QStringLiteral("全局变量可在流程中引用；按分组管理，支持 Bool / Int / Float / String 四种基本类型。"), this);
    hint->setStyleSheet(QStringLiteral("color: #8a9aaa; font-size: 12px;"));

    auto *buttonBox = new QDialogButtonBox(QDialogButtonBox::Ok | QDialogButtonBox::Cancel, this);
    connect(buttonBox, &QDialogButtonBox::accepted, this, [this]() {
        saveToSettings();
        accept();
    });
    connect(buttonBox, &QDialogButtonBox::rejected, this, &QDialog::reject);

    auto *mainLayout = new QVBoxLayout(this);
    mainLayout->addWidget(splitter, 1);
    mainLayout->addWidget(hint);
    mainLayout->addWidget(buttonBox);

    if (m_readOnly) {
        btnAddGroup->setEnabled(false);
        btnRenameGroup->setEnabled(false);
        btnRemoveGroup->setEnabled(false);
        btnAddVar->setEnabled(false);
        btnEditVar->setEnabled(false);
        btnRemoveVar->setEnabled(false);
        btnApplyValue->setEnabled(false);
        m_editValue->setReadOnly(true);
        buttonBox->button(QDialogButtonBox::Ok)->setEnabled(false);
    }

    loadFromSettings();
    refreshGroupList();
    if (m_groupList->count() > 0)
        m_groupList->setCurrentRow(0);
}

void GlobalVariablesDialog::loadFromSettings()
{
    const AppSettings *settings = AppSettings::instance();
    m_groups = settings->globalVariableGroups();
    m_variables = settings->globalVariables();
    if (m_groups.isEmpty())
        m_groups.append(makeDefaultGroup());
}

void GlobalVariablesDialog::saveToSettings()
{
    AppSettings *settings = AppSettings::instance();
    settings->setGlobalVariableGroups(m_groups);
    settings->setGlobalVariables(m_variables);
    settings->save();
    emit AppSettingsSignals::instance()->globalVariablesChanged();
}

void GlobalVariablesDialog::refreshGroupList()
{
    const QString selectedId = currentGroupId();
    m_groupList->clear();
    int restoreRow = 0;
    for (int i = 0; i < m_groups.size(); ++i) {
        const GlobalVariableGroup &group = m_groups.at(i);
        auto *item = new QListWidgetItem(group.name, m_groupList);
        item->setData(Qt::UserRole, group.id);
        if (group.id == selectedId)
            restoreRow = i;
    }
    if (m_groupList->count() > 0)
        m_groupList->setCurrentRow(restoreRow);
}

QString GlobalVariablesDialog::currentGroupId() const
{
    if (!m_groupList || !m_groupList->currentItem())
        return m_groups.isEmpty() ? QString() : m_groups.first().id;
    return m_groupList->currentItem()->data(Qt::UserRole).toString();
}

QVector<GlobalVariableEntry> GlobalVariablesDialog::variablesForCurrentGroup() const
{
    const QString groupId = currentGroupId();
    const QString keyword = m_editSearch ? m_editSearch->text().trimmed() : QString();
    QVector<GlobalVariableEntry> result;
    for (const GlobalVariableEntry &entry : m_variables) {
        if (entry.groupId != groupId)
            continue;
        if (!keyword.isEmpty() && !entry.name.contains(keyword, Qt::CaseInsensitive))
            continue;
        result.append(entry);
    }
    return result;
}

int GlobalVariablesDialog::variableRowToIndex(int row) const
{
    const QVector<GlobalVariableEntry> visible = variablesForCurrentGroup();
    if (row < 0 || row >= visible.size())
        return -1;
    const QString id = visible.at(row).id;
    for (int i = 0; i < m_variables.size(); ++i) {
        if (m_variables.at(i).id == id)
            return i;
    }
    return -1;
}

void GlobalVariablesDialog::refreshVariableTable()
{
    const QVector<GlobalVariableEntry> visible = variablesForCurrentGroup();
    m_table->setRowCount(visible.size());
    for (int row = 0; row < visible.size(); ++row) {
        const GlobalVariableEntry &entry = visible.at(row);
        m_table->setItem(row, 0, new QTableWidgetItem(entry.name));
        m_table->setItem(row, 1, new QTableWidgetItem(globalVariableTypeDisplayName(entry.dataType)));
        m_table->setItem(row, 2, new QTableWidgetItem(entry.value));
        m_table->setItem(row, 3, new QTableWidgetItem(entry.description));
    }
    m_table->clearSelection();
    m_editValue->clear();
}

void GlobalVariablesDialog::onGroupSelectionChanged()
{
    refreshVariableTable();
}

void GlobalVariablesDialog::onSearchChanged(const QString &)
{
    refreshVariableTable();
}

bool GlobalVariablesDialog::ensureEditable()
{
    if (!m_readOnly)
        return true;
    QMessageBox::information(this, QStringLiteral("只读"), QStringLiteral("当前账号无编辑权限"));
    return false;
}

void GlobalVariablesDialog::onAddGroup()
{
    if (!ensureEditable())
        return;

    bool ok = false;
    const QString name = QInputDialog::getText(this, QStringLiteral("添加分组"),
                                                 QStringLiteral("分组名称:"), QLineEdit::Normal,
                                                 QStringLiteral("新分组"), &ok).trimmed();
    if (!ok || name.isEmpty())
        return;

    for (const GlobalVariableGroup &group : m_groups) {
        if (group.name == name) {
            QMessageBox::warning(this, QStringLiteral("重复"), QStringLiteral("分组名称已存在"));
            return;
        }
    }

    m_groups.append(GlobalVariableGroup::createNew(name));
    refreshGroupList();
    m_groupList->setCurrentRow(m_groupList->count() - 1);
}

void GlobalVariablesDialog::onRenameGroup()
{
    if (!ensureEditable())
        return;

    const int row = m_groupList->currentRow();
    if (row < 0 || row >= m_groups.size())
        return;

    bool ok = false;
    const QString name = QInputDialog::getText(this, QStringLiteral("重命名分组"),
                                                 QStringLiteral("分组名称:"), QLineEdit::Normal,
                                                 m_groups.at(row).name, &ok).trimmed();
    if (!ok || name.isEmpty())
        return;

    for (int i = 0; i < m_groups.size(); ++i) {
        if (i != row && m_groups.at(i).name == name) {
            QMessageBox::warning(this, QStringLiteral("重复"), QStringLiteral("分组名称已存在"));
            return;
        }
    }

    m_groups[row].name = name;
    refreshGroupList();
    m_groupList->setCurrentRow(row);
}

void GlobalVariablesDialog::onRemoveGroup()
{
    if (!ensureEditable())
        return;

    const int row = m_groupList->currentRow();
    if (row < 0 || row >= m_groups.size())
        return;

    if (m_groups.size() <= 1) {
        QMessageBox::warning(this, QStringLiteral("无法删除"), QStringLiteral("至少保留一个分组"));
        return;
    }

    const GlobalVariableGroup group = m_groups.at(row);
    int varCount = 0;
    for (const GlobalVariableEntry &entry : m_variables) {
        if (entry.groupId == group.id)
            ++varCount;
    }
    if (varCount > 0) {
        QMessageBox::warning(this, QStringLiteral("无法删除"),
                             QStringLiteral("分组「%1」下仍有 %2 个变量，请先删除或移动后再删分组")
                                 .arg(group.name)
                                 .arg(varCount));
        return;
    }

    const auto answer = QMessageBox::question(this, QStringLiteral("确认删除"),
                                              QStringLiteral("确定删除分组「%1」吗？").arg(group.name));
    if (answer != QMessageBox::Yes)
        return;

    m_groups.removeAt(row);
    refreshGroupList();
    if (m_groupList->count() > 0)
        m_groupList->setCurrentRow(qMin(row, m_groupList->count() - 1));
}

void GlobalVariablesDialog::onAddVariable()
{
    if (!ensureEditable())
        return;

    const QString groupId = currentGroupId();
    if (groupId.isEmpty())
        return;

    GlobalVariableEntry draft = GlobalVariableEntry::createNew(groupId);
    GlobalVariableEditDialog dialog(draft, this);
    if (dialog.exec() != QDialog::Accepted)
        return;

    const GlobalVariableEntry entry = dialog.entry();
    for (const GlobalVariableEntry &existing : m_variables) {
        if (existing.groupId == entry.groupId && existing.name == entry.name) {
            QMessageBox::warning(this, QStringLiteral("重复"), QStringLiteral("该分组下变量名已存在"));
            return;
        }
    }

    m_variables.append(entry);
    refreshVariableTable();
}

void GlobalVariablesDialog::onEditVariable()
{
    if (!ensureEditable())
        return;

    const int index = variableRowToIndex(m_table->currentRow());
    if (index < 0)
        return;

    GlobalVariableEditDialog dialog(m_variables.at(index), this);
    if (dialog.exec() != QDialog::Accepted)
        return;

    const GlobalVariableEntry entry = dialog.entry();
    for (int i = 0; i < m_variables.size(); ++i) {
        if (i == index)
            continue;
        if (m_variables.at(i).groupId == entry.groupId && m_variables.at(i).name == entry.name) {
            QMessageBox::warning(this, QStringLiteral("重复"), QStringLiteral("该分组下变量名已存在"));
            return;
        }
    }

    m_variables[index] = entry;
    refreshVariableTable();
}

void GlobalVariablesDialog::onRemoveVariable()
{
    if (!ensureEditable())
        return;

    const int index = variableRowToIndex(m_table->currentRow());
    if (index < 0)
        return;

    const GlobalVariableEntry entry = m_variables.at(index);
    const auto answer = QMessageBox::question(this, QStringLiteral("确认删除"),
                                              QStringLiteral("确定删除变量「%1」吗？").arg(entry.name));
    if (answer != QMessageBox::Yes)
        return;

    m_variables.removeAt(index);
    refreshVariableTable();
}

void GlobalVariablesDialog::onApplyValue()
{
    if (!ensureEditable())
        return;

    const int index = variableRowToIndex(m_table->currentRow());
    if (index < 0) {
        QMessageBox::information(this, QStringLiteral("提示"), QStringLiteral("请先选择变量"));
        return;
    }

    GlobalVariableEntry &entry = m_variables[index];
    QString valueError;
    if (!validateGlobalVariableValue(entry.dataType, m_editValue->text(), &valueError)) {
        QMessageBox::warning(this, QStringLiteral("参数错误"), valueError);
        return;
    }

    entry.value = normalizeGlobalVariableValue(entry.dataType, m_editValue->text());
    refreshVariableTable();
    m_table->selectRow(m_table->currentRow());
}
