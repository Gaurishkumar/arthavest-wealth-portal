namespace WealthPortal.Domain.Common;

/// <summary>
/// A business rule was broken. The API turns this into HTTP 422.
/// <paramref name="code"/> is a stable identifier the frontend can branch on;
/// the message is safe to show to the user.
/// </summary>
public sealed class DomainException(string code, string message) : Exception(message)
{
    public string Code { get; } = code;
}
