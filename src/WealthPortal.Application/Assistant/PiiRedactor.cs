using System.Text.RegularExpressions;

namespace WealthPortal.Application.Assistant;

/// <summary>
/// Replaces personal identifiers with labels before text leaves our systems.
/// Pattern-based, so it catches structured identifiers but not, for example, a name typed in a sentence.
/// </summary>
public static partial class PiiRedactor
{
    /// <param name="names">Names we know belong to the customer, replaced as whole words.</param>
    public static string Redact(string text, params IEnumerable<string> names)
    {
        foreach (var name in names.Where(n => n.Length >= 2).OrderByDescending(n => n.Length))
            text = Regex.Replace(text, $@"\b{Regex.Escape(name)}\b", "[NAME]", RegexOptions.IgnoreCase);

        // Order matters: longer and more specific patterns first, so a card number
        // is not half-matched by the account-number rule.
        text = Email().Replace(text, "[EMAIL]");
        text = Pan().Replace(text, "[PAN]");
        text = Ifsc().Replace(text, "[IFSC]");
        text = Card().Replace(text, "[CARD]");
        text = Aadhaar().Replace(text, "[AADHAAR]");
        text = Phone().Replace(text, "[PHONE]");
        text = Account().Replace(text, "[ACCOUNT]");
        return text;
    }

    [GeneratedRegex(@"[A-Za-z0-9._%+-]{1,64}@[A-Za-z0-9-]{1,63}(?:\.[A-Za-z0-9-]{1,63}){1,5}")]
    private static partial Regex Email();

    // Written together in any case, or in capitals with spaces. Lower case with spaces would match "about 2026 a".
    [GeneratedRegex(@"\b(?:[A-Za-z]{5}[0-9]{4}[A-Za-z]|[A-Z]{5}[ -][0-9]{4}[ -]?[A-Z])\b")]
    private static partial Regex Pan();

    [GeneratedRegex(@"\b[A-Za-z]{4}0[A-Za-z0-9]{6}\b")]
    private static partial Regex Ifsc();

    // 13 to 19 digits, optionally split by single spaces or dashes.
    [GeneratedRegex(@"(?<!\d)\d(?:[ -]?\d){12,18}(?!\d)")]
    private static partial Regex Card();

    [GeneratedRegex(@"(?<!\d)[2-9]\d{3}[ -]?\d{4}[ -]?\d{4}(?!\d)")]
    private static partial Regex Aadhaar();

    [GeneratedRegex(@"(?<!\d)(?:\+?91[ -]?)?[6-9](?:[ -]?\d){9}(?!\d)")]
    private static partial Regex Phone();

    // Not preceded by a letter or dash, so references such as AV-2026-000042 survive.
    [GeneratedRegex(@"(?<![\dA-Za-z-])\d(?:[ -]?\d){8,17}(?!\d)")]
    private static partial Regex Account();
}
