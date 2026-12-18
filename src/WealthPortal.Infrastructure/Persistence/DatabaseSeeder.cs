using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using WealthPortal.Application.Abstractions;
using WealthPortal.Domain.Common;
using WealthPortal.Domain.Customers;
using WealthPortal.Domain.Documents;
using WealthPortal.Domain.Products;
using WealthPortal.Infrastructure.Identity;

namespace WealthPortal.Infrastructure.Persistence;

public sealed class SeedOptions
{
    public const string Section = "Seed";

    /// <summary>Creates demo logins. Set only in appsettings.Development.json.</summary>
    public string? DemoPassword { get; set; }

    /// <summary>First administrator for a real environment. Ignored once any admin exists.</summary>
    public string? AdminEmail { get; set; }
    public string? AdminPassword { get; set; }
}

/// <summary>Idempotent: safe to run at every start.</summary>
public sealed class DatabaseSeeder(
    AppDbContext db, UserManager<AppUser> users, RoleManager<IdentityRole<Guid>> roles,
    IFieldHasher hasher, IOptions<SeedOptions> options, TimeProvider clock, ILogger<DatabaseSeeder> logger)
{
    public async Task SeedAsync(CancellationToken ct = default)
    {
        foreach (var role in Roles.All)
            if (!await roles.RoleExistsAsync(role))
                await roles.CreateAsync(new IdentityRole<Guid>(role));

        var existing = await db.Products.Select(p => p.Code).ToListAsync(ct);
        db.Products.AddRange(Catalogue().Where(d => !existing.Contains(d.Code)).Select(Product.Create));
        await db.SaveChangesAsync(ct);

        await SeedFirstAdminAsync();
        await SeedDemoUsersAsync(ct);
    }

    private async Task SeedFirstAdminAsync()
    {
        var o = options.Value;
        if (string.IsNullOrWhiteSpace(o.AdminEmail) || string.IsNullOrWhiteSpace(o.AdminPassword)) return;
        if ((await users.GetUsersInRoleAsync(Roles.Admin)).Count > 0) return;
        await EnsureUserAsync(o.AdminEmail, "Administrator", Roles.Admin, o.AdminPassword);
    }

    private async Task SeedDemoUsersAsync(CancellationToken ct)
    {
        if (options.Value.DemoPassword is not { Length: > 0 } password) return;

        await EnsureUserAsync("admin@arthavest.test", "Asha Menon", Roles.Admin, password);
        await EnsureUserAsync("officer@arthavest.test", "Kabir Rao", Roles.KycOfficer, password);
        await EnsureUserAsync("officer2@arthavest.test", "Neha Kulkarni", Roles.KycOfficer, password);
        await EnsureUserAsync("agent@arthavest.test", "Sam Dsouza", Roles.SupportAgent, password);
        var customer = await EnsureUserAsync("customer@arthavest.test", "Ira Sharma", Roles.Customer, password);

        if (!await db.Profiles.AnyAsync(p => p.UserId == customer.Id, ct))
        {
            db.Profiles.Add(CustomerProfile.Create(
                customer.Id,
                new ProfileDetails("Ira Sharma", new DateOnly(1994, 6, 18), "9876543210", "14 Lake View Road",
                    "Hyderabad", "Telangana", "500081", EmploymentType.Salaried, 1_450_000m, RiskAppetite.Moderate),
                "AAAPS1234C", hasher.Hash, clock.GetUtcNow()));
            await db.SaveChangesAsync(ct);
        }
        logger.LogInformation("Demo users are available");
    }

    private async Task<AppUser> EnsureUserAsync(string email, string fullName, string role, string password)
    {
        if (await users.FindByEmailAsync(email) is { } found) return found;
        var user = new AppUser { UserName = email, Email = email, FullName = fullName, IsActive = true, CreatedAt = clock.GetUtcNow() };
        Check(await users.CreateAsync(user, password));
        Check(await users.AddToRoleAsync(user, role));
        return user;
    }

    private static void Check(IdentityResult result)
    {
        if (!result.Succeeded)
            throw new InvalidOperationException("Seeding failed: " + string.Join("; ", result.Errors.Select(e => e.Description)));
    }

    /// <summary>Illustrative products (assumption A-07).</summary>
    private static IEnumerable<ProductDefinition> Catalogue() =>
    [
        new("SAV-PRIME", "Prime Savings Account", ProductCategory.Savings,
            "Everyday banking that earns while it waits",
            "A digital savings account with daily balance interest, no minimum balance charges and instant transfers. A simple first step into the rest of the portfolio.",
            4.00m, "interest per year", 1_000m, 500_000m, 18, 100, 0m, null,
            [DocumentType.IdentityProof, DocumentType.AddressProof]),
        new("FD-SECURE", "Secure Fixed Deposit", ProductCategory.FixedDeposit,
            "A fixed rate for a fixed time",
            "Lock in today's rate for six months to five years. Suited to goals with a known date and investors who prefer certainty over growth.",
            7.25m, "interest per year", 10_000m, 10_000_000m, 18, 100, 0m, new TenureRange(6, 60),
            [DocumentType.IdentityProof, DocumentType.AddressProof]),
        new("SIP-GROWTH", "Growth SIP", ProductCategory.MutualFund,
            "Small monthly amounts, invested with discipline",
            "A systematic investment plan into a diversified equity fund. Returns depend on the market and are not guaranteed.",
            11.80m, "5-year average, not guaranteed", 500m, 200_000m, 18, 75, 250_000m, new TenureRange(12, 240),
            [DocumentType.IdentityProof, DocumentType.AddressProof]),
        new("PMS-SELECT", "Select Managed Portfolio", ProductCategory.ManagedPortfolio,
            "A portfolio manager for larger investments",
            "A discretionary portfolio of Indian equities managed by a dedicated team, with quarterly reviews. Returns depend on the market and are not guaranteed.",
            13.40m, "3-year average, not guaranteed", 5_000_000m, 100_000_000m, 21, 75, 2_500_000m, null,
            [DocumentType.IdentityProof, DocumentType.AddressProof, DocumentType.IncomeProof, DocumentType.Photograph]),
        new("PL-FLEX", "Flexi Personal Loan", ProductCategory.Loan,
            "Borrow for what matters, repay on your terms",
            "An unsecured personal loan with fixed monthly instalments and no prepayment charge after twelve instalments.",
            10.75m, "interest per year, from", 50_000m, 2_500_000m, 21, 60, 300_000m, new TenureRange(12, 60),
            [DocumentType.IdentityProof, DocumentType.AddressProof, DocumentType.IncomeProof]),
    ];
}
