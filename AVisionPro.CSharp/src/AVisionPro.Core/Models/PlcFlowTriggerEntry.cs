namespace AVisionPro.Core.Models;

public sealed class PlcFlowTriggerEntry
{
    public string Id { get; set; } = string.Empty;
    public string VariableId { get; set; } = string.Empty;
    public string FromValue { get; set; } = "0";
    public string ToValue { get; set; } = "1";
    public string FlowId { get; set; } = string.Empty;
    public bool Enabled { get; set; } = true;

    public string ConditionText => $"{FromValue} → {ToValue}";

    public static PlcFlowTriggerEntry CreateNew() => new()
    {
        Id = Guid.NewGuid().ToString("N"),
        FromValue = "0",
        ToValue = "1",
    };
}
