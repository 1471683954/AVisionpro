namespace AVisionPro.Core.Models;

public enum PlcDataType
{
    Int16 = 0,
    Int32,
    Float,
    Bool,
    String,
}

public sealed class PlcVariableEntry
{
    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public int DbNumber { get; set; } = 1;
    public int Offset { get; set; }
    public int ByteSize { get; set; } = 2;
    public PlcDataType DataType { get; set; } = PlcDataType.Int16;

    public string AddressText => $"DB{DbNumber}.DBB{Offset}";

    public static string DataTypeDisplayName(PlcDataType type) => type switch
    {
        PlcDataType.Int32 => "Int32",
        PlcDataType.Float => "Float",
        PlcDataType.Bool => "Bool",
        PlcDataType.String => "String",
        _ => "Int16",
    };

    public static int DefaultByteSizeForType(PlcDataType type) => type switch
    {
        PlcDataType.Int32 or PlcDataType.Float => 4,
        PlcDataType.Bool => 1,
        PlcDataType.String => 22,
        _ => 2,
    };

    public static PlcDataType DataTypeFromString(string? text) => text switch
    {
        "Int32" => PlcDataType.Int32,
        "Float" => PlcDataType.Float,
        "Bool" => PlcDataType.Bool,
        "String" => PlcDataType.String,
        _ => PlcDataType.Int16,
    };
}
