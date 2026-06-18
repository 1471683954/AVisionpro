#include "VisionServerEditDialog.h"

#include <QCheckBox>
#include <QDialogButtonBox>
#include <QFormLayout>
#include <QLineEdit>
#include <QMessageBox>
#include <QSpinBox>
#include <QUuid>
#include <QVBoxLayout>

VisionServerEditDialog::VisionServerEditDialog(const VisionServerEntry &entry, QWidget *parent)
    : QDialog(parent)
    , m_entry(entry)
{
    setWindowTitle(entry.id.isEmpty() ? QStringLiteral("添加视觉服务器")
                                      : QStringLiteral("编辑视觉服务器"));
    setModal(true);
    resize(380, 220);

    m_editName = new QLineEdit(entry.name, this);
    m_editHost = new QLineEdit(entry.host, this);
    m_spinPort = new QSpinBox(this);
    m_spinPort->setRange(1, 65535);
    m_spinPort->setValue(entry.port > 0 ? entry.port : 8888);
    m_chkAutoReconnect = new QCheckBox(QStringLiteral("自动重连"), this);
    m_chkAutoReconnect->setChecked(entry.autoReconnect);

    auto *formLayout = new QFormLayout;
    formLayout->addRow(QStringLiteral("名称:"), m_editName);
    formLayout->addRow(QStringLiteral("服务器地址:"), m_editHost);
    formLayout->addRow(QStringLiteral("端口:"), m_spinPort);
    formLayout->addRow(QString(), m_chkAutoReconnect);

    auto *buttonBox = new QDialogButtonBox(QDialogButtonBox::Ok | QDialogButtonBox::Cancel, this);
    connect(buttonBox, &QDialogButtonBox::accepted, this, [this]() {
        if (m_editName->text().trimmed().isEmpty()) {
            QMessageBox::warning(this, QStringLiteral("参数错误"), QStringLiteral("请输入服务器名称"));
            return;
        }
        if (m_editHost->text().trimmed().isEmpty()) {
            QMessageBox::warning(this, QStringLiteral("参数错误"), QStringLiteral("请输入服务器地址"));
            return;
        }
        accept();
    });
    connect(buttonBox, &QDialogButtonBox::rejected, this, &QDialog::reject);

    auto *mainLayout = new QVBoxLayout(this);
    mainLayout->addLayout(formLayout);
    mainLayout->addWidget(buttonBox);
}

VisionServerEntry VisionServerEditDialog::entry() const
{
    VisionServerEntry result = m_entry;
    if (result.id.isEmpty())
        result.id = QUuid::createUuid().toString(QUuid::WithoutBraces);
    result.name = m_editName->text().trimmed();
    result.host = m_editHost->text().trimmed();
    result.port = static_cast<quint16>(m_spinPort->value());
    result.autoReconnect = m_chkAutoReconnect->isChecked();
    return result;
}
