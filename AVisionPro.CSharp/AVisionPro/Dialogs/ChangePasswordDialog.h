#ifndef CHANGEPASSWORDDIALOG_H
#define CHANGEPASSWORDDIALOG_H

#include <QDialog>

class QLineEdit;

class ChangePasswordDialog : public QDialog
{
    Q_OBJECT

public:
    explicit ChangePasswordDialog(QWidget *parent = nullptr);

    QString oldPassword() const;
    QString newPassword() const;
    QString confirmPassword() const;

private:
    QLineEdit *m_editOldPassword;
    QLineEdit *m_editNewPassword;
    QLineEdit *m_editConfirmPassword;
};

#endif // CHANGEPASSWORDDIALOG_H
