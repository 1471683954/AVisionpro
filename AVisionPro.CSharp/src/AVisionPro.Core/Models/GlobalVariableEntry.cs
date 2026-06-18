namespace AVisionPro.Core.Models;

public enum GlobalVariableType
{
    Bool = 0,
    Int,
    Float,
    String,
}

public sealed class GlobalVariableGroup
{
    public const string DefaultGroupId = "default-global-group";

    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;

    public static GlobalVariableGroup CreateDefault() => new()
    {
        Id = DefaultGroupId,
        Name = "默认分组",
    };

    public static GlobalVariableGroup CreateNew(string name) => new()
    {
        Id = Guid.NewGuid().ToString("N"),
        Name = name,
    };
}

public sealed class GlobalVariableEntry
{
    public string Id { get; set; } = string.Empty;
    public string GroupId { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public GlobalVariableType DataType { get; set; } = GlobalVariableType.Bool;
    public string Value { get; set; } = "false";
    public string Description { get; set; } = string.Empty;

    public string DisplayText => Name;

    public static GlobalVariableEntry CreateNew(string groupId) => new()
    {
        Id = Guid.NewGuid().ToString("N"),
        GroupId = groupId,
        DataType = GlobalVariableType.Bool,
        Value = DefaultValueForType(GlobalVariableType.Bool),
    };

    public static string DefaultValueForType(GlobalVariableType type) => type switch
    {
        GlobalVariableType.Int => "0",
        GlobalVariableType.Float => "0",
        GlobalVariableType.String => string.Empty,
        _ => "false",
    };
}

public static class GlobalVariableValidation
{
    public static string TypeDisplayName(GlobalVariableType type) => type switch
    {
        GlobalVariableType.Int => "Int",
        GlobalVariableType.Float => "Float",
        GlobalVariableType.String => "String",
        _ => "Bool",
    };

    public static GlobalVariableType TypeFromString(string? text) => text switch
    {
        "Int" => GlobalVariableType.Int,
        "Float" => GlobalVariableType.Float,
        "String" => GlobalVariableType.String,
        _ => GlobalVariableType.Bool,
    };

    public static bool Validate(GlobalVariableType type, string raw, out string? errorMessage)
    {
        var text = raw.Trim();
        switch (type)
        {
            case GlobalVariableType.Bool:
                var lower = text.ToLowerInvariant();
                if (lower is "true" or "false" or "1" or "0" or "yes" or "no" or "on" or "off")
                {
                    errorMessage = null;
                    return true;
                }

                errorMessage = "Bool 值应为 true/false 或 0/1";
                return false;
            case GlobalVariableType.Int:
                if (long.TryParse(text, out _))
                {
                    errorMessage = null;
                    return true;
                }

                errorMessage = "Int 值应为整数";
                return false;
            case GlobalVariableType.Float:
                if (double.TryParse(text, out _))
                {
                    errorMessage = null;
                    return true;
                }

                errorMessage = "Float 值应为数字";
                return false;
            default:
                errorMessage = null;
                return true;
        }
    }

    public static string Normalize(GlobalVariableType type, string raw)
    {
        switch (type)
        {
            case GlobalVariableType.Bool:
                var lower = raw.Trim().ToLowerInvariant();
                return lower is "1" or "true" or "yes" or "on" ? "true" : "false";
            case GlobalVariableType.Int:
                return long.Parse(raw.Trim()).ToString();
            case GlobalVariableType.Float:
                return double.Parse(raw.Trim()).ToString("G15");
            default:
                return raw;
        }
    }
}
