namespace AVisionPro.Auth;

public enum UserRole
{
    None = 0,
    Operator,
    Engineer,
    Admin,
}

public static class UserRoleExtensions
{
    public static string DisplayName(this UserRole role) => role switch
    {
        UserRole.Operator => "操作员",
        UserRole.Engineer => "工程师",
        UserRole.Admin => "管理员",
        _ => "未登录",
    };

    public static bool AtLeast(this UserRole current, UserRole required) =>
        (int)current >= (int)required;
}
