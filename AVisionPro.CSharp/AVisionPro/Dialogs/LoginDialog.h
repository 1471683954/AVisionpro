#ifndef LOGINDIALOG_H
#define LOGINDIALOG_H

#include <QDialog>

class QComboBox;
class QLineEdit;
class QLabel;

class LoginDialog : public QDialog
{
    Q_OBJECT

public:
    explicit LoginDialog(QWidget *parent = nullptr);

    QString username() const;
    QString password() const;

private:
    QComboBox *m_comboRole;
    QLineEdit *m_editUsername;
    QLineEdit *m_editPassword;
    QLabel *m_lblHint;
};

#endif // LOGINDIALOG_H
