#ifndef AUTHMANAGER_H
#define AUTHMANAGER_H

#include <QObject>
#include <QHash>
#include <QString>
#include "UserRole.h"

class AuthManager : public QObject
{
    Q_OBJECT

public:
    static AuthManager *instance();

    bool isLoggedIn() const;
    QString currentUsername() const;
    UserRole currentRole() const;

    bool login(const QString &username, const QString &password, QString *errorMessage = nullptr);
    void logout();
    bool changePassword(const QString &oldPassword, const QString &newPassword, QString *errorMessage = nullptr);

    bool canAccessPlcSettings() const;
    bool canEditPlcSettings() const;
    bool canAccessSystemSettings() const;
    bool canEditSystemSettings() const;

signals:
    void loginStateChanged(bool loggedIn);
    void userChanged(const QString &username, UserRole role);

private:
    explicit AuthManager(QObject *parent = nullptr);

    void loadPasswordOverrides();
    void savePasswordOverride(const QString &username, const QString &password);
    QString passwordForUser(const QString &username) const;
    UserRole roleForUser(const QString &username) const;

    QString m_username;
    UserRole m_role;
    QHash<QString, QString> m_passwordOverrides;
};

#endif // AUTHMANAGER_H
