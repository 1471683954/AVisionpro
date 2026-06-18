namespace AVisionPro.Scripting;

public enum ScriptPortValueType
{
    Bool = 0,
    Byte,
    SByte,
    Int16,
    UInt16,
    Int32,
    UInt32,
    Int64,
    UInt64,
    Float,
    Double,
    Decimal,
    Char,
    String,
}

public static class ScriptPortValueTypeNames
{
    public static IReadOnlyList<ScriptPortValueType> All { get; } =
    [
        ScriptPortValueType.Bool,
        ScriptPortValueType.Byte,
        ScriptPortValueType.SByte,
        ScriptPortValueType.Int16,
        ScriptPortValueType.UInt16,
        ScriptPortValueType.Int32,
        ScriptPortValueType.UInt32,
        ScriptPortValueType.Int64,
        ScriptPortValueType.UInt64,
        ScriptPortValueType.Float,
        ScriptPortValueType.Double,
        ScriptPortValueType.Decimal,
        ScriptPortValueType.Char,
        ScriptPortValueType.String,
    ];

    public static string ToName(ScriptPortValueType type) => type switch
    {
        ScriptPortValueType.Bool => "Bool",
        ScriptPortValueType.Byte => "Byte",
        ScriptPortValueType.SByte => "SByte",
        ScriptPortValueType.Int16 => "Int16",
        ScriptPortValueType.UInt16 => "UInt16",
        ScriptPortValueType.Int32 => "Int32",
        ScriptPortValueType.UInt32 => "UInt32",
        ScriptPortValueType.Int64 => "Int64",
        ScriptPortValueType.UInt64 => "UInt64",
        ScriptPortValueType.Float => "Float",
        ScriptPortValueType.Double => "Double",
        ScriptPortValueType.Decimal => "Decimal",
        ScriptPortValueType.Char => "Char",
        _ => "String",
    };

    public static ScriptPortValueType FromName(string? name) => name switch
    {
        "Bool" => ScriptPortValueType.Bool,
        "Byte" => ScriptPortValueType.Byte,
        "SByte" => ScriptPortValueType.SByte,
        "Int16" => ScriptPortValueType.Int16,
        "UInt16" => ScriptPortValueType.UInt16,
        "Int" or "Int32" => ScriptPortValueType.Int32,
        "UInt32" => ScriptPortValueType.UInt32,
        "Int64" => ScriptPortValueType.Int64,
        "UInt64" => ScriptPortValueType.UInt64,
        "Float" or "Single" => ScriptPortValueType.Float,
        "Double" => ScriptPortValueType.Double,
        "Decimal" => ScriptPortValueType.Decimal,
        "Char" => ScriptPortValueType.Char,
        _ => ScriptPortValueType.String,
    };

    public static bool IsInteger(ScriptPortValueType type) => type switch
    {
        ScriptPortValueType.Byte or ScriptPortValueType.SByte or ScriptPortValueType.Int16
            or ScriptPortValueType.UInt16 or ScriptPortValueType.Int32 or ScriptPortValueType.UInt32
            or ScriptPortValueType.Int64 or ScriptPortValueType.UInt64 => true,
        _ => false,
    };

    public static bool IsFloatingPoint(ScriptPortValueType type) => type switch
    {
        ScriptPortValueType.Float or ScriptPortValueType.Double or ScriptPortValueType.Decimal => true,
        _ => false,
    };
}
