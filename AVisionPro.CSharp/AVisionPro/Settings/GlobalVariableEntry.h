#ifndef GLOBALVARIABLEENTRY_H
#define GLOBALVARIABLEENTRY_H

#include <QString>
#include <QUuid>

enum class GlobalVariableType {
    Bool = 0,
    Int,
    Float,
    String
};

inline QString globalVariableTypeDisplayName(GlobalVariableType type)
{
    switch (type) {
    case GlobalVariableType::Int:
        return QStringLiteral("Int");
    case GlobalVariableType::Float:
        return QStringLiteral("Float");
    case GlobalVariableType::String:
        return QStringLiteral("String");
    default:
        return QStringLiteral("Bool");
    }
}

inline GlobalVariableType globalVariableTypeFromString(const QString &text)
{
    if (text == QStringLiteral("Int"))
        return GlobalVariableType::Int;
    if (text == QStringLiteral("Float"))
        return GlobalVariableType::Float;
    if (text == QStringLiteral("String"))
        return GlobalVariableType::String;
    return GlobalVariableType::Bool;
}

inline QString defaultValueForGlobalVariableType(GlobalVariableType type)
{
    switch (type) {
    case GlobalVariableType::Int:
        return QStringLiteral("0");
    case GlobalVariableType::Float:
        return QStringLiteral("0");
    case GlobalVariableType::String:
        return QString();
    default:
        return QStringLiteral("false");
    }
}

inline bool validateGlobalVariableValue(GlobalVariableType type, const QString &raw, QString *errorMessage = nullptr)
{
    const QString text = raw.trimmed();
    switch (type) {
    case GlobalVariableType::Bool: {
        const QString lower = text.toLower();
        if (lower == QStringLiteral("true") || lower == QStringLiteral("false")
            || lower == QStringLiteral("1") || lower == QStringLiteral("0")
            || lower == QStringLiteral("yes") || lower == QStringLiteral("no")
            || lower == QStringLiteral("on") || lower == QStringLiteral("off")) {
            return true;
        }
        if (errorMessage)
            *errorMessage = QStringLiteral("Bool 值应为 true/false 或 0/1");
        return false;
    }
    case GlobalVariableType::Int: {
        bool ok = false;
        text.toLongLong(&ok);
        if (ok)
            return true;
        if (errorMessage)
            *errorMessage = QStringLiteral("Int 值应为整数");
        return false;
    }
    case GlobalVariableType::Float: {
        bool ok = false;
        text.toDouble(&ok);
        if (ok)
            return true;
        if (errorMessage)
            *errorMessage = QStringLiteral("Float 值应为数字");
        return false;
    }
    case GlobalVariableType::String:
        return true;
    }
    return true;
}

inline QString normalizeGlobalVariableValue(GlobalVariableType type, const QString &raw)
{
    switch (type) {
    case GlobalVariableType::Bool: {
        const QString lower = raw.trimmed().toLower();
        if (lower == QStringLiteral("1") || lower == QStringLiteral("true")
            || lower == QStringLiteral("yes") || lower == QStringLiteral("on"))
            return QStringLiteral("true");
        return QStringLiteral("false");
    }
    case GlobalVariableType::Int:
        return QString::number(raw.trimmed().toLongLong());
    case GlobalVariableType::Float:
        return QString::number(raw.trimmed().toDouble(), 'g', 15);
    default:
        return raw;
    }
}

struct GlobalVariableGroup
{
    QString id;
    QString name;

    static GlobalVariableGroup createNew(const QString &name = QStringLiteral("新分组"))
    {
        GlobalVariableGroup group;
        group.id = QUuid::createUuid().toString(QUuid::WithoutBraces);
        group.name = name;
        return group;
    }
};

struct GlobalVariableEntry
{
    QString id;
    QString groupId;
    QString name;
    GlobalVariableType dataType = GlobalVariableType::Bool;
    QString value;
    QString description;

    static GlobalVariableEntry createNew(const QString &groupId)
    {
        GlobalVariableEntry entry;
        entry.id = QUuid::createUuid().toString(QUuid::WithoutBraces);
        entry.groupId = groupId;
        entry.name = QStringLiteral("变量1");
        entry.dataType = GlobalVariableType::Bool;
        entry.value = defaultValueForGlobalVariableType(entry.dataType);
        return entry;
    }

    QString displayText() const
    {
        return name;
    }
};

#endif // GLOBALVARIABLEENTRY_H
