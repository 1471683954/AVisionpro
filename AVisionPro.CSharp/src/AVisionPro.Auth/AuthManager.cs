using AVisionPro.Core.Settings;

namespace AVisionPro.Auth;

public sealed class AuthManager
{
    private static readonly Lazy<AuthManager> InstanceLazy = new(() => new AuthManager());
    public static AuthManager Instance => InstanceLazy.Value;

    private readonly Dictionary<string, string> _passwordOverrides = new(StringComparer.OrdinalIgnoreCase);
    private string _username = string.Empty;
    private UserRole _role = UserRole.None;

    private AuthManager() => LoadPasswordOverrides();

    public event EventHandler<bool>? LoginStateChanged;
    public event EventHandler<UserChangedEventArgs>? UserChanged;

    public bool IsLoggedIn => _role != UserRole.None;
    public string CurrentUsername => _username;
    public UserRole CurrentRole => _role;

    public bool Login(string username, string password, out string? errorMessage)
    {
        errorMessage = null;
        var trimmedUser = username.Trim();
        if (string.IsNullOrEmpty(trimmedUser))
        {
            errorMessage = "请输入用户名";
            return false;
        }

        if (string.IsNullOrEmpty(password))
        {
            errorMessage = "请输入密码";
            return false;
        }

        var role = RoleForUser(trimmedUser);
        if (role == UserRole.None)
        {
            errorMessage = "用户名不存在";
            return false;
        }

        if (PasswordForUser(trimmedUser) != password)
        {
            errorMessage = "密码错误";
            return false;
        }

        _username = trimmedUser;
        _role = role;
        LoginStateChanged?.Invoke(this, true);
        UserChanged?.Invoke(this, new UserChangedEventArgs(_username, _role));
        return true;
    }

    public void Logout()
    {
        if (!IsLoggedIn)
            return;

        _username = string.Empty;
        _role = UserRole.None;
        LoginStateChanged?.Invoke(this, false);
        UserChanged?.Invoke(this, new UserChangedEventArgs(string.Empty, UserRole.None));
    }

    public bool ChangePassword(string oldPassword, string newPassword, out string? errorMessage)
    {
        errorMessage = null;
        if (!IsLoggedIn)
        {
            errorMessage = "请先登录";
            return false;
        }

        if (PasswordForUser(_username) != oldPassword)
        {
            errorMessage = "原密码错误";
            return false;
        }

        if (newPassword.Length < 4)
        {
            errorMessage = "新密码至少 4 位";
            return false;
        }

        SavePasswordOverride(_username, newPassword);
        return true;
    }

    public bool CanAccessPlcSettings() => _role.AtLeast(UserRole.Engineer);
    public bool CanEditPlcSettings() => _role.AtLeast(UserRole.Engineer);
    public bool CanAccessSystemSettings() => _role.AtLeast(UserRole.Admin);
    public bool CanEditSystemSettings() => _role.AtLeast(UserRole.Admin);

    private void LoadPasswordOverrides()
    {
        var ini = new QtIniSettings();
        if (!ini.Exists)
            return;

        ini.Reload();
        var countText = ini.GetValue("Auth", "count");
        if (int.TryParse(countText, out var count) && count > 0)
        {
            for (var i = 0; i < count; i++)
            {
                var user = ini.GetValue("Auth", $"user_{i}/name");
                var password = ini.GetValue("Auth", $"user_{i}/password");
                if (!string.IsNullOrEmpty(user) && password != null)
                    _passwordOverrides[user] = password;
            }
            return;
        }

        foreach (var key in ini.GetKeys("Auth"))
        {
            if (key.EndsWith("_password", StringComparison.Ordinal))
            {
                var user = key[..^9];
                var password = ini.GetValue("Auth", key);
                if (password != null)
                    _passwordOverrides[user] = password;
            }
        }
    }

    private void SavePasswordOverride(string username, string password)
    {
        _passwordOverrides[username] = password;
        var ini = new QtIniSettings();
        ini.Reload();
        ini.SetValue("Auth", username + "_password", password);
        ini.Save();
    }

    private static string PasswordForUser(string username, IReadOnlyDictionary<string, string> overrides)
    {
        if (overrides.TryGetValue(username, out var overridePassword))
            return overridePassword;

        return username.ToLowerInvariant() switch
        {
            "admin" or "engineer" or "operator" => "123456",
            _ => string.Empty,
        };
    }

    private string PasswordForUser(string username) => PasswordForUser(username, _passwordOverrides);

    private static UserRole RoleForUser(string username) => username.ToLowerInvariant() switch
    {
        "admin" => UserRole.Admin,
        "engineer" => UserRole.Engineer,
        "operator" => UserRole.Operator,
        _ => UserRole.None,
    };
}

public sealed class UserChangedEventArgs : EventArgs
{
    public UserChangedEventArgs(string username, UserRole role)
    {
        Username = username;
        Role = role;
    }

    public string Username { get; }
    public UserRole Role { get; }
}
