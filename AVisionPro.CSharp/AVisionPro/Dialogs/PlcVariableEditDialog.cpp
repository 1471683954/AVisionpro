#include "PlcVariableEditDialog.h"

#include <QComboBox>
#include <QDialogButtonBox>
#include <QFormLayout>
#include <QLineEdit>
#include <QMessageBox>
#include <QSpinBox>
#include <QVBoxLayout>

PlcVariableEditDialog::PlcVariableEditDialog(const PlcVariableEntry &entry, int defaultDbNumber, QWidget *parent)
    : QDialog(parent)
    , m_entry(entry)
{
    setWindowTitle(entry.id.isEmpty() ? QStringLiteral("添加 PLC 变量")
                                      : QStringLiteral("编辑 PLC 变量"));
    setModal(true);
    resize(380, 260);

    m_editName = new QLineEdit(entry.name, this);
    m_spinDbNumber = new QSpinBox(this);
    m_spinDbNumber->setRange(1, 65535);
    m_spinDbNumber->setValue(entry.dbNumber > 0 ? entry.dbNumber : defaultDbNumber);
    m_spinOffset = new QSpinBox(this);
    m_spinOffset->setRange(0, 65535);
    m_spinOffset->setValue(entry.offset);
    m_spinByteSize = new QSpinBox(this);
    m_spinByteSize->setRange(1, 256);
    m_spinByteSize->setValue(entry.byteSize > 0 ? entry.byteSize : defaultByteSizeForType(entry.dataType));

    m_comboDataType = new QComboBox(this);
    m_comboDataType->addItem(plcDataTypeDisplayName(PlcDataType::Int16), static_cast<int>(PlcDataType::Int16));
    m_comboDataType->addItem(plcDataTypeDisplayName(PlcDataType::Int32), static_cast<int>(PlcDataType::Int32));
    m_comboDataType->addItem(plcDataTypeDisplayName(PlcDataType::Float), static_cast<int>(PlcDataType::Float));
    m_comboDataType->addItem(plcDataTypeDisplayName(PlcDataType::Bool), static_cast<int>(PlcDataType::Bool));
    m_comboDataType->addItem(plcDataTypeDisplayName(PlcDataType::String), static_cast<int>(PlcDataType::String));
    const int typeIndex = m_comboDataType->findData(static_cast<int>(entry.dataType));
    if (typeIndex >= 0)
        m_comboDataType->setCurrentIndex(typeIndex);

    auto *formLayout = new QFormLayout;
    formLayout->addRow(QStringLiteral("变量名:"), m_editName);
    formLayout->addRow(QStringLiteral("DB 块号:"), m_spinDbNumber);
    formLayout->addRow(QStringLiteral("字节偏移:"), m_spinOffset);
    formLayout->addRow(QStringLiteral("数据类型:"), m_comboDataType);
    formLayout->addRow(QStringLiteral("字节长度:"), m_spinByteSize);

    auto *buttonBox = new QDialogButtonBox(QDialogButtonBox::Ok | QDialogButtonBox::Cancel, this);
    connect(buttonBox, &QDialogButtonBox::accepted, this, [this]() {
        if (m_editName->text().trimmed().isEmpty()) {
            QMessageBox::warning(this, QStringLiteral("参数错误"), QStringLiteral("请输入变量名"));
            return;
        }
        accept();
    });
    connect(buttonBox, &QDialogButtonBox::rejected, this, &QDialog::reject);
    connect(m_comboDataType, QOverload<int>::of(&QComboBox::currentIndexChanged), this,
            &PlcVariableEditDialog::onDataTypeChanged);

    auto *mainLayout = new QVBoxLayout(this);
    mainLayout->addLayout(formLayout);
    mainLayout->addWidget(buttonBox);
}

PlcVariableEntry PlcVariableEditDialog::entry() const
{
    PlcVariableEntry result = m_entry;
    if (result.id.isEmpty())
        result.id = PlcVariableEntry::createNew().id;
    result.name = m_editName->text().trimmed();
    result.dbNumber = m_spinDbNumber->value();
    result.offset = m_spinOffset->value();
    result.byteSize = m_spinByteSize->value();
    result.dataType = static_cast<PlcDataType>(m_comboDataType->currentData().toInt());
    return result;
}

void PlcVariableEditDialog::onDataTypeChanged(int index)
{
    Q_UNUSED(index)
    const PlcDataType type = static_cast<PlcDataType>(m_comboDataType->currentData().toInt());
    m_spinByteSize->setValue(defaultByteSizeForType(type));
}
