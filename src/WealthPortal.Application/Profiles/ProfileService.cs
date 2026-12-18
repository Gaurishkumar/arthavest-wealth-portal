using System.ComponentModel.DataAnnotations;
using Microsoft.EntityFrameworkCore;
using WealthPortal.Application.Abstractions;
using WealthPortal.Application.Common;
using WealthPortal.Domain.Common;
using WealthPortal.Domain.Customers;

namespace WealthPortal.Application.Profiles;

public sealed record SaveProfileRequest(
    [Required, StringLength(120, MinimumLength = 2)] string FullName,
    DateOnly DateOfBirth,
    [Required, RegularExpression(@"^[6-9]\d{9}$", ErrorMessage = "Enter a 10-digit Indian mobile number.")] string PhoneNumber,
    [RegularExpression(@"^[A-Za-z]{5}\d{4}[A-Za-z]$", ErrorMessage = "Enter a valid PAN, for example ABCDE1234F.")] string? TaxId,
    [Required, StringLength(200)] string AddressLine,
    [Required, StringLength(80)] string City,
    [Required, StringLength(80)] string State,
    [Required, RegularExpression(@"^[1-9]\d{5}$", ErrorMessage = "Enter a 6-digit PIN code.")] string PostalCode,
    EmploymentType EmploymentType,
    [AmountRange(0)] decimal AnnualIncome,
    RiskAppetite RiskAppetite);

/// <summary>Never contains the full PAN.</summary>
public sealed record ProfileDto(
    string FullName, DateOnly DateOfBirth, string PhoneNumber, string MaskedTaxId,
    string AddressLine, string City, string State, string PostalCode,
    EmploymentType EmploymentType, decimal AnnualIncome, RiskAppetite RiskAppetite, DateTimeOffset UpdatedAt)
{
    public static ProfileDto From(CustomerProfile p) => new(
        p.FullName, p.DateOfBirth, p.PhoneNumber, p.MaskedTaxId,
        p.AddressLine, p.City, p.State, p.PostalCode,
        p.EmploymentType, p.AnnualIncome, p.RiskAppetite, p.UpdatedAt);
}

public sealed class ProfileService(
    IAppDbContext db, ICurrentUser user, IUserDirectory users, IFieldHasher hasher, IAuditTrail audit, TimeProvider clock)
{
    public async Task<ProfileDto?> GetAsync(CancellationToken ct)
    {
        var profile = await db.Profiles.AsNoTracking().SingleOrDefaultAsync(p => p.UserId == user.Id, ct);
        return profile is null ? null : ProfileDto.From(profile);
    }

    public async Task<ProfileDto> SaveAsync(SaveProfileRequest request, CancellationToken ct)
    {
        var now = clock.GetUtcNow();
        var details = new ProfileDetails(
            request.FullName, request.DateOfBirth, request.PhoneNumber,
            request.AddressLine, request.City, request.State, request.PostalCode,
            request.EmploymentType, request.AnnualIncome, request.RiskAppetite);

        var profile = await db.Profiles.SingleOrDefaultAsync(p => p.UserId == user.Id, ct);
        if (profile is null)
        {
            profile = CustomerProfile.Create(user.Id, details, request.TaxId ?? "", hasher.Hash, now);
            if (await db.Profiles.AnyAsync(p => p.TaxIdHash == profile.TaxIdHash, ct))
                throw new ConflictException("tax_id_in_use", "This PAN is already linked to another customer. Contact support if this is yours.");
            db.Profiles.Add(profile);
            audit.Record("profile.created", nameof(CustomerProfile), user.Id);
        }
        else
        {
            if (!string.IsNullOrWhiteSpace(request.TaxId) &&
                CustomerProfile.NormalizeTaxId(request.TaxId) != profile.TaxId)
                throw new DomainException("tax_id_locked", "PAN cannot be changed here. Contact support.");
            profile.Update(details, now);
            audit.Record("profile.updated", nameof(CustomerProfile), user.Id);
        }

        // The login has its own copy of the name, used by the sidebar, support desk and AI redaction.
        // Same unit of work, so the two copies change together or not at all.
        await users.SetFullNameAsync(user.Id, profile.FullName, ct);
        await db.SaveChangesAsync(ct);
        return ProfileDto.From(profile);
    }
}
