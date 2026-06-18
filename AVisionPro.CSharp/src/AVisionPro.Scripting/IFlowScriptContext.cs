namespace AVisionPro.Scripting;

public interface IFlowScriptContext
{
    bool TryGetInput(string key, out string? value);

    string GetInputString(string key);

    int GetInputInt(string key);

    float GetInputFloat(string key);

    bool GetInputBool(string key);

    T GetInput<T>(string key);

    void SetOutput(string sourceKey, object? value);
}
