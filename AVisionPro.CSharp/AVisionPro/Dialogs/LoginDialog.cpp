#include "LoginDialog.h"

#include <QComboBox>
#include <QDialogButtonBox>
#include <QFormLayout>
#include <QLabel>
#include <QLineEdit>
#include <QVBoxLayout>

LoginDialog::LoginDialog(QWidget *parent)
    : QDialog(parent)
{
    setWindowTitle(QStringLiteral("用户登录"));
    setModal(true);
    resize(360, 220);

    m_comboRole = new QComboBox(this);
    m_comboRole->addItem(QStringLiteral("操作员 (operator)"), QStringLiteral("operator"));
    m_comboRole->addItem(QStringLiteral("工程师 (engineer)"), QStringLiteral("engineer"));
    m_comboRole->addItem(QStringLiteral("管理员 (admin)"), QStringLiteral("admin"));

    m_editUsername = new QLineEdit(this);
    m_editUsername->setPlaceholderText(QStringLiteral("用户名"));

    m_editPassword = new QLineEdit(this);
    m_editPassword->setEchoMode(QLineEdit::Password);
    m_editPassword->setPlaceholderText(QStringLiteral("密码"));

    m_lblHint = new QLabel(QStringLiteral("默认密码: 123456"), this);
    m_lblHint->setStyleSheet(QStringLiteral("color: #8a9aaa;"));

    auto *formLayout = new QFormLayout;
    formLayout->addRow(QStringLiteral("权限级别:"), m_comboRole);
    formLayout->addRow(QStringLiteral("用户名:"), m_editUsername);
    formLayout->addRow(QStringLiteral("密码:"), m_editPassword);

    auto *buttonBox = new QDialogButtonBox(QDialogButtonBox::Ok | QDialogButtonBox::Cancel, this);
    connect(buttonBox, &QDialogButtonBox::accepted, this, &QDialog::accept);
    connect(buttonBox, &QDialogButtonBox::rejected, this, &QDialog::reject);

    connect(m_comboRole, QOverload<int>::of(&QComboBox::currentIndexChanged), this, [this](int index) {
        m_editUsername->setText(m_comboRole->itemData(index).toString());
    });

    auto *mainLayout = new QVBoxLayout(this);
    mainLayout->addLayout(formLayout);
    mainLayout->addWidget(m_lblHint);
    mainLayout->addWidget(buttonBox);

    m_editUsername->setText(QStringLiteral("operator"));
}

QString LoginDialog::username() const
{
    return m_editUsername->text().trimmed();
}

QString LoginDialog::password() const
{
    return m_editPassword->text();
}
