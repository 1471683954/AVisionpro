#include "ChangePasswordDialog.h"

#include <QDialogButtonBox>
#include <QFormLayout>
#include <QLineEdit>
#include <QVBoxLayout>

ChangePasswordDialog::ChangePasswordDialog(QWidget *parent)
    : QDialog(parent)
{
    setWindowTitle(QStringLiteral("修改密码"));
    setModal(true);
    resize(360, 200);

    m_editOldPassword = new QLineEdit(this);
    m_editOldPassword->setEchoMode(QLineEdit::Password);

    m_editNewPassword = new QLineEdit(this);
    m_editNewPassword->setEchoMode(QLineEdit::Password);

    m_editConfirmPassword = new QLineEdit(this);
    m_editConfirmPassword->setEchoMode(QLineEdit::Password);

    auto *formLayout = new QFormLayout;
    formLayout->addRow(QStringLiteral("原密码:"), m_editOldPassword);
    formLayout->addRow(QStringLiteral("新密码:"), m_editNewPassword);
    formLayout->addRow(QStringLiteral("确认密码:"), m_editConfirmPassword);

    auto *buttonBox = new QDialogButtonBox(QDialogButtonBox::Ok | QDialogButtonBox::Cancel, this);
    connect(buttonBox, &QDialogButtonBox::accepted, this, &QDialog::accept);
    connect(buttonBox, &QDialogButtonBox::rejected, this, &QDialog::reject);

    auto *mainLayout = new QVBoxLayout(this);
    mainLayout->addLayout(formLayout);
    mainLayout->addWidget(buttonBox);
}

QString ChangePasswordDialog::oldPassword() const
{
    return m_editOldPassword->text();
}

QString ChangePasswordDialog::newPassword() const
{
    return m_editNewPassword->text();
}

QString ChangePasswordDialog::confirmPassword() const
{
    return m_editConfirmPassword->text();
}
