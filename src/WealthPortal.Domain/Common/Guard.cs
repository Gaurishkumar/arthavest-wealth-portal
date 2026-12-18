namespace WealthPortal.Domain.Common;

/// <summary>Small helpers that keep entity methods free of repeated null checks.</summary>
internal static class Guard
{
    public static string Required(string? value, string field, int maxLength)
    {
        var trimmed = value?.Trim();
        if (string.IsNullOrEmpty(trimmed))
            throw new DomainException("value_required", $"{field} is required.");
        if (trimmed.Length > maxLength)
            throw new DomainException("value_too_long", $"{field} must be at most {maxLength} characters.");
        return trimmed;
    }
}
