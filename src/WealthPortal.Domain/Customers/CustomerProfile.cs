using System.Text.RegularExpressions;
using WealthPortal.Domain.Common;

namespace WealthPortal.Domain.Customers;

public enum EmploymentType { Salaried, SelfEmployed, BusinessOwner, Student, Retired, Unemployed }

public enum RiskAppetite { Conservative, Moderate, Aggressive }

/// <summary>
/// Everything the bank needs to know about a customer beyond login details.
/// Shares its primary key with the user (one-to-one). Rows exist only once the
/// profile is complete, so "has a profile" means "has a complete profile".
/// </summary>
public sealed partial class CustomerProfile
{
    public const int MinimumAge = 18;

    private CustomerProfile() { } // EF Core needs a parameterless constructor.

    public Guid UserId { get; private set; }
    public string FullName { get; private set; } = "";
    public DateOnly DateOfBirth { get; private set; }
    public string PhoneNumber { get; private set; } = "";

    /// <summary>PAN. Plain text in memory, AES-encrypted in the database.</summary>
    public string TaxId { get; private set; } = "";

    /// <summary>Keyed hash of <see cref="TaxId"/>. Lets the database enforce uniqueness without reading the PAN.</summary>
    public string TaxIdHash { get; private set; } = "";

    public string AddressLine { get; private set; } = "";
    public string City { get; private set; } = "";
    public string State { get; private set; } = "";
    public string PostalCode { get; private set; } = "";
    public EmploymentType EmploymentType { get; private set; }
    public decimal AnnualIncome { get; private set; }
    public RiskAppetite RiskAppetite { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }
    public byte[] RowVersion { get; private set; } = [];

    public string MaskedTaxId => TaxId.Length == 10 ? $"{TaxId[..2]}******{TaxId[^2..]}" : "**********";

    public static CustomerProfile Create(
        Guid userId, ProfileDetails details, string taxId, Func<string, string> hashTaxId, DateTimeOffset now)
    {
        var normalized = NormalizeTaxId(taxId);
        var profile = new CustomerProfile
        {
            UserId = userId,
            TaxId = normalized,
            TaxIdHash = hashTaxId(normalized),
            CreatedAt = now,
        };
        profile.Apply(details, now);
        return profile;
    }

    /// <summary>PAN is fixed after creation: changing a tax identity must go through a person, not a form.</summary>
    public void Update(ProfileDetails details, DateTimeOffset now) => Apply(details, now);

    public int AgeOn(DateOnly date)
    {
        var age = date.Year - DateOfBirth.Year;
        // Not yet had this year's birthday.
        return date < DateOfBirth.AddYears(age) ? age - 1 : age;
    }

    private void Apply(ProfileDetails d, DateTimeOffset now)
    {
        FullName = Guard.Required(d.FullName, "Full name", 120);
        AddressLine = Guard.Required(d.AddressLine, "Address", 200);
        City = Guard.Required(d.City, "City", 80);
        State = Guard.Required(d.State, "State", 80);

        PhoneNumber = Guard.Required(d.PhoneNumber, "Phone number", 15);
        if (!PhonePattern().IsMatch(PhoneNumber))
            throw new DomainException("phone_invalid", "Enter a 10-digit Indian mobile number, for example 9876543210.");

        PostalCode = Guard.Required(d.PostalCode, "PIN code", 6);
        if (!PostalCodePattern().IsMatch(PostalCode))
            throw new DomainException("postal_code_invalid", "Enter a 6-digit PIN code.");

        if (d.AnnualIncome < 0)
            throw new DomainException("income_invalid", "Annual income cannot be negative.");

        DateOfBirth = d.DateOfBirth;
        var age = AgeOn(DateOnly.FromDateTime(now.UtcDateTime));
        if (age is < MinimumAge or > 120)
            throw new DomainException("age_invalid", $"You must be at least {MinimumAge} years old to open a profile.");

        EmploymentType = d.EmploymentType;
        AnnualIncome = d.AnnualIncome;
        RiskAppetite = d.RiskAppetite;
        UpdatedAt = now;
    }

    public static string NormalizeTaxId(string? taxId)
    {
        var normalized = Guard.Required(taxId, "PAN", 10).ToUpperInvariant();
        if (!TaxIdPattern().IsMatch(normalized))
            throw new DomainException("tax_id_invalid", "Enter a valid PAN, for example ABCDE1234F.");
        return normalized;
    }

    // [GeneratedRegex] compiles the pattern at build time: faster and checked by the compiler.
    // \z instead of $ so a trailing newline is not accepted.
    [GeneratedRegex(@"^[A-Z]{5}[0-9]{4}[A-Z]\z")]
    private static partial Regex TaxIdPattern();

    [GeneratedRegex(@"^[6-9][0-9]{9}\z")]
    private static partial Regex PhonePattern();

    [GeneratedRegex(@"^[1-9][0-9]{5}\z")]
    private static partial Regex PostalCodePattern();
}

/// <summary>The editable part of a profile, grouped so methods do not take twelve parameters.</summary>
public sealed record ProfileDetails(
    string FullName, DateOnly DateOfBirth, string PhoneNumber,
    string AddressLine, string City, string State, string PostalCode,
    EmploymentType EmploymentType, decimal AnnualIncome, RiskAppetite RiskAppetite);
