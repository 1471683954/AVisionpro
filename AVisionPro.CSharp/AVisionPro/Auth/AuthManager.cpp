#include "AuthManager.h"

#include <QHash>
#include <QSettings>

AuthManager *AuthManager::instance()
{
    static AuthManager s_instance;
    return &s_instance;
}

AuthManager::AuthManager(QObject *parent)
    : QObject(parent)
    , m_role(UserRole::None)
{
    loadPasswordOverrides();
}

bool AuthManager::isLoggedIn() const
{
    return m_role != UserRole::None;
}

QString AuthManager::currentUsername() const
{
    return m_username;
}

UserRole AuthManager::currentRole() const
{
    return m_role;
}

bool AuthManager::login(const QString &username, const QString &password, QString *errorMessage)
{
    const QString trimmedUser = username.trimmed();
    if (trimmedUser.isEmpty()) {
        if (errorMessage)
            *errorMessage = QStringLiteral("请输入用户名");
        return false;
    }
    if (password.isEmpty()) {
        if (errorMessage)
            *errorMessage = QStringLiteral("请输入密码");
        return false;
    }

    const UserRole role = roleForUser(trimmedUser);
    if (role == UserRole::None) {
        if (errorMessage)
            *errorMessage = QStringLiteral("用户名不存在");
        return false;
    }

    if (passwordForUser(trimmedUser) != password) {
        if (errorMessage)
            *errorMessage = QStringLiteral("密码错误");
        return false;
    }

    m_username = trimmedUser;
    m_role = role;
    emit loginStateChanged(true);
    emit userChanged(m_username, m_role);
    return true;
}

void AuthManager::logout()
{
    if (!isLoggedIn())
        return;

    m_username.clear();
    m_role = UserRole::None;
    emit loginStateChanged(false);
    emit userChanged(QString(), UserRole::None);
}

bool AuthManager::changePassword(const QString &oldPassword, const QString &newPassword, QString *errorMessage)
{
    if (!isLoggedIn()) {
        if (errorMessage)
            *errorMessage = QStringLiteral("请先登录");
        return false;
    }
    if (oldPassword != passwordForUser(m_username)) {
        if (errorMessage)
            *errorMessage = QStringLiteral("原密码错误");
        return false;
    }
    if (newPassword.length() < 4) {
        if (errorMessage)
            *errorMessage = QStringLiteral("新密码至少 4 位");
        return false;
    }

    savePasswordOverride(m_username, newPassword);
    return true;
}

bool AuthManager::canAccessPlcSettings() const
{
    return roleAtLeast(m_role, UserRole::Engineer);
}

bool AuthManager::canEditPlcSettings() const
{
    return roleAtLeast(m_role, UserRole::Engineer);
}

bool AuthManager::canAccessSystemSettings() const
{
    return roleAtLeast(m_role, UserRole::Admin);
}

bool AuthManager::canEditSystemSettings() const
{
    return roleAtLeast(m_role, UserRole::Admin);
}

void AuthManager::loadPasswordOverrides()
{
    QSettings settings;
    settings.beginGroup(QStringLiteral("Auth"));
    const QStringList keys = settings.childKeys();
    for (const QString &key : keys) {
        if (key.endsWith(QStringLiteral("_password")))
            m_passwordOverrides[key.left(key.length() - 9)] = settings.value(key).toString();
    }
    settings.endGroup();
}

void AuthManager::savePasswordOverride(const QString &username, const QString &password)
{
    m_passwordOverrides[username] = password;
    QSettings settings;
    settings.beginGroup(QStringLiteral("Auth"));
    settings.setValue(username + QStringLiteral("_password"), password);
    settings.endGroup();
}

QString AuthManager::passwordForUser(const QString &username) const
{
    if (m_passwordOverrides.contains(username))
        return m_passwordOverrides.value(username);

    if (username == QStringLiteral("admin"))
        return QStringLiteral("123456");
    if (username == QStringLiteral("engineer"))
        return QStringLiteral("123456");
    if (username == QStringLiteral("operator"))
        return QStringLiteral("123456");
    return QString();
}

UserRole AuthManager::roleForUser(const QString &username) const
{
    if (username == QStringLiteral("admin"))
        return UserRole::Admin;
    if (username == QStringLiteral("engineer"))
        return UserRole::Engineer;
    if (username == QStringLiteral("operator"))
        return UserRole::Operator;
    return UserRole::None;
}
