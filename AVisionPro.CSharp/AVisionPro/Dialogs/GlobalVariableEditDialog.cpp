#include "GlobalVariableEditDialog.h"

#include <QComboBox>
#include <QDialogButtonBox>
#include <QFormLayout>
#include <QLineEdit>
#include <QMessageBox>
#include <QTextEdit>
#include <QVBoxLayout>

GlobalVariableEditDialog::GlobalVariableEditDialog(const GlobalVariableEntry &entry, QWidget *parent)
    : QDialog(parent)
    , m_entry(entry)
{
    setWindowTitle(entry.id.isEmpty() ? QStringLiteral("添加全局变量")
                                      : QStringLiteral("编辑全局变量"));
    setModal(true);
    resize(420, 280);

    m_editName = new QLineEdit(entry.name, this);
    m_comboDataType = new QComboBox(this);
    m_comboDataType->addItem(globalVariableTypeDisplayName(GlobalVariableType::Bool),
                             static_cast<int>(GlobalVariableType::Bool));
    m_comboDataType->addItem(globalVariableTypeDisplayName(GlobalVariableType::Int),
                             static_cast<int>(GlobalVariableType::Int));
    m_comboDataType->addItem(globalVariableTypeDisplayName(GlobalVariableType::Float),
                             static_cast<int>(GlobalVariableType::Float));
    m_comboDataType->addItem(globalVariableTypeDisplayName(GlobalVariableType::String),
                             static_cast<int>(GlobalVariableType::String));
    const int typeIndex = m_comboDataType->findData(static_cast<int>(entry.dataType));
    if (typeIndex >= 0)
        m_comboDataType->setCurrentIndex(typeIndex);

    m_editValue = new QLineEdit(entry.value, this);
    m_editDescription = new QTextEdit(entry.description, this);
    m_editDescription->setMaximumHeight(72);
    m_editDescription->setPlaceholderText(QStringLiteral("可选备注"));

    auto *formLayout = new QFormLayout;
    formLayout->addRow(QStringLiteral("变量名:"), m_editName);
    formLayout->addRow(QStringLiteral("数据类型:"), m_comboDataType);
    formLayout->addRow(QStringLiteral("当前值:"), m_editValue);
    formLayout->addRow(QStringLiteral("备注:"), m_editDescription);

    auto *buttonBox = new QDialogButtonBox(QDialogButtonBox::Ok | QDialogButtonBox::Cancel, this);
    connect(buttonBox, &QDialogButtonBox::accepted, this, [this]() {
        const QString name = m_editName->text().trimmed();
        if (name.isEmpty()) {
            QMessageBox::warning(this, QStringLiteral("参数错误"), QStringLiteral("请输入变量名"));
            return;
        }
        const auto type = static_cast<GlobalVariableType>(m_comboDataType->currentData().toInt());
        QString valueError;
        if (!validateGlobalVariableValue(type, m_editValue->text(), &valueError)) {
            QMessageBox::warning(this, QStringLiteral("参数错误"), valueError);
            return;
        }
        accept();
    });
    connect(buttonBox, &QDialogButtonBox::rejected, this, &QDialog::reject);
    connect(m_comboDataType, QOverload<int>::of(&QComboBox::currentIndexChanged), this,
            &GlobalVariableEditDialog::onDataTypeChanged);

    auto *mainLayout = new QVBoxLayout(this);
    mainLayout->addLayout(formLayout);
    mainLayout->addWidget(buttonBox);
}

GlobalVariableEntry GlobalVariableEditDialog::entry() const
{
    GlobalVariableEntry result = m_entry;
    if (result.id.isEmpty())
        result.id = GlobalVariableEntry::createNew(result.groupId).id;
    result.name = m_editName->text().trimmed();
    result.dataType = static_cast<GlobalVariableType>(m_comboDataType->currentData().toInt());
    result.value = normalizeGlobalVariableValue(result.dataType, m_editValue->text());
    result.description = m_editDescription->toPlainText().trimmed();
    return result;
}

void GlobalVariableEditDialog::onDataTypeChanged(int index)
{
    Q_UNUSED(index)
    const auto type = static_cast<GlobalVariableType>(m_comboDataType->currentData().toInt());
    m_editValue->setPlaceholderText(defaultValueForGlobalVariableType(type));
}
