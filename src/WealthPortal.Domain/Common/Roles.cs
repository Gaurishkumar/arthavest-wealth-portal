namespace WealthPortal.Domain.Common;

public static class Roles
{
    public const string Customer = "Customer";
    public const string KycOfficer = "KycOfficer";
    public const string SupportAgent = "SupportAgent";
    public const string Admin = "Admin";

    public static readonly IReadOnlyList<string> All = [Customer, KycOfficer, SupportAgent, Admin];
    public static readonly IReadOnlyList<string> Staff = [KycOfficer, SupportAgent, Admin];
}
