#ifndef USERROLE_H
#define USERROLE_H

#include <QString>

enum class UserRole {
    None = 0,
    Operator,
    Engineer,
    Admin
};

inline QString userRoleDisplayName(UserRole role)
{
    switch (role) {
    case UserRole::Operator:
        return QStringLiteral("操作员");
    case UserRole::Engineer:
        return QStringLiteral("工程师");
    case UserRole::Admin:
        return QStringLiteral("管理员");
    default:
        return QStringLiteral("未登录");
    }
}

inline bool roleAtLeast(UserRole current, UserRole required)
{
    return static_cast<int>(current) >= static_cast<int>(required);
}

#endif // USERROLE_H
