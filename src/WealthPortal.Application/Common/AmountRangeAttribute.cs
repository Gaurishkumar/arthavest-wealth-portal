using System.ComponentModel.DataAnnotations;

namespace WealthPortal.Application.Common;

/// <summary>
/// The built-in [Range(int, int)] converts the value to int first and throws on three billion, which would be a 500.
/// This one compares decimals.
/// </summary>
[AttributeUsage(AttributeTargets.Property | AttributeTargets.Parameter)]
public sealed class AmountRangeAttribute(int minimum) : ValidationAttribute("Enter an amount between {0} and 1,00,00,00,000.")
{
    public const decimal Maximum = 1_000_000_000m;

    public override bool IsValid(object? value) => value is null || (value is decimal d && d >= minimum && d <= Maximum);

    public override string FormatErrorMessage(string name) => string.Format(ErrorMessageString, minimum);
}
