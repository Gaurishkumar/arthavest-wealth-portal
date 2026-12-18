using Microsoft.EntityFrameworkCore;
using WealthPortal.Application.Abstractions;
using WealthPortal.Application.Common;
using WealthPortal.Domain.Customers;
using WealthPortal.Domain.Documents;
using WealthPortal.Domain.Products;

namespace WealthPortal.Application.Products;

public sealed record ProductDto(
    Guid Id, string Code, string Name, ProductCategory Category, string Tagline, string Description,
    decimal IndicativeRate, string RateLabel, decimal MinAmount, decimal MaxAmount,
    int MinAge, int MaxAge, decimal MinAnnualIncome, int? MinTenureMonths, int? MaxTenureMonths,
    bool IsActive, IReadOnlyList<DocumentType> RequiredDocuments,
    bool? IsEligible, IReadOnlyList<string> EligibilityProblems)
{
    /// <summary><paramref name="profile"/> is null when the viewer has none; eligibility is then unknown.</summary>
    public static ProductDto From(Product p, CustomerProfile? profile, DateOnly today)
    {
        var problems = profile is null ? [] : p.CheckEligibility(profile, today);
        return new ProductDto(
            p.Id, p.Code, p.Name, p.Category, p.Tagline, p.Description,
            p.IndicativeRate, p.RateLabel, p.MinAmount, p.MaxAmount,
            p.MinAge, p.MaxAge, p.MinAnnualIncome, p.MinTenureMonths, p.MaxTenureMonths,
            p.IsActive, p.RequiredDocuments,
            profile is null ? null : problems.Count == 0, problems);
    }
}

public sealed class ProductService(IAppDbContext db, ICurrentUser user, IAuditTrail audit, TimeProvider clock)
{
    public async Task<IReadOnlyList<ProductDto>> ListAsync(bool includeInactive, CancellationToken ct)
    {
        var profile = await FindProfileAsync(ct);
        var products = await db.Products.AsNoTracking()
            .Include(p => p.DocumentRequirements)
            .Where(p => includeInactive || p.IsActive)
            .OrderBy(p => p.Category).ThenBy(p => p.Name)
            .ToListAsync(ct);
        return products.Select(p => ProductDto.From(p, profile, Today)).ToList();
    }

    public async Task<ProductDto> GetAsync(Guid id, CancellationToken ct)
    {
        var product = await db.Products.AsNoTracking()
            .Include(p => p.DocumentRequirements)
            .SingleOrDefaultAsync(p => p.Id == id && p.IsActive, ct)
            ?? throw new NotFoundException("Product");
        return ProductDto.From(product, await FindProfileAsync(ct), Today);
    }

    public async Task SetActiveAsync(Guid id, bool active, CancellationToken ct)
    {
        var product = await db.Products.SingleOrDefaultAsync(p => p.Id == id, ct)
            ?? throw new NotFoundException("Product");
        product.SetActive(active);
        audit.Record(active ? "product.enabled" : "product.disabled", nameof(Product), id, product.Code);
        await db.SaveChangesAsync(ct);
    }

    private DateOnly Today => DateOnly.FromDateTime(clock.GetUtcNow().UtcDateTime);

    private async Task<CustomerProfile?> FindProfileAsync(CancellationToken ct) =>
        user.IdOrNull is { } id
            ? await db.Profiles.AsNoTracking().SingleOrDefaultAsync(p => p.UserId == id, ct)
            : null;
}
