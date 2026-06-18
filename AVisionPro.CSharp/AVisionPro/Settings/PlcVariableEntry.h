#ifndef PLCVARIABLEENTRY_H
#define PLCVARIABLEENTRY_H

#include <QString>
#include <QUuid>

enum class PlcDataType {
    Int16 = 0,
    Int32,
    Float,
    Bool,
    String
};

inline QString plcDataTypeDisplayName(PlcDataType type)
{
    switch (type) {
    case PlcDataType::Int32:
        return QStringLiteral("Int32");
    case PlcDataType::Float:
        return QStringLiteral("Float");
    case PlcDataType::Bool:
        return QStringLiteral("Bool");
    case PlcDataType::String:
        return QStringLiteral("String");
    default:
        return QStringLiteral("Int16");
    }
}

inline int defaultByteSizeForType(PlcDataType type)
{
    switch (type) {
    case PlcDataType::Int32:
    case PlcDataType::Float:
        return 4;
    case PlcDataType::Bool:
        return 1;
    case PlcDataType::String:
        return 22; // STRING[20] = 2 字节头 + 20 字符
    default:
        return 2;
    }
}

inline PlcDataType plcDataTypeFromString(const QString &text)
{
    if (text == QStringLiteral("Int32"))
        return PlcDataType::Int32;
    if (text == QStringLiteral("Float"))
        return PlcDataType::Float;
    if (text == QStringLiteral("Bool"))
        return PlcDataType::Bool;
    if (text == QStringLiteral("String"))
        return PlcDataType::String;
    return PlcDataType::Int16;
}

struct PlcVariableEntry
{
    QString id;
    QString name;
    int dbNumber;
    int offset;
    int byteSize;
    PlcDataType dataType;

    PlcVariableEntry()
        : dbNumber(1)
        , offset(0)
        , byteSize(2)
        , dataType(PlcDataType::Int16)
    {
    }

    static PlcVariableEntry createNew()
    {
        PlcVariableEntry entry;
        entry.id = QUuid::createUuid().toString(QUuid::WithoutBraces);
        entry.name = QStringLiteral("变量1");
        return entry;
    }

    QString addressText() const
    {
        return QStringLiteral("DB%1.DBB%2").arg(dbNumber).arg(offset);
    }
};

#endif // PLCVARIABLEENTRY_H
