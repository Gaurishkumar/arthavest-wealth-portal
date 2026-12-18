using WealthPortal.Domain.Common;
using WealthPortal.Domain.Customers;
using WealthPortal.Domain.Documents;

namespace WealthPortal.Domain.Products;

public enum ProductCategory { Savings, FixedDeposit, MutualFund, ManagedPortfolio, Loan }

public sealed class Product
{
    private readonly List<ProductDocumentRequirement> _documentRequirements = [];

    private Product() { }

    public Guid Id { get; private set; }
    public string Code { get; private set; } = "";
    public string Name { get; private set; } = "";
    public ProductCategory Category { get; private set; }
    public string Tagline { get; private set; } = "";
    public string Description { get; private set; } = "";
    public decimal IndicativeRate { get; private set; }
    public string RateLabel { get; private set; } = "";
    public decimal MinAmount { get; private set; }
    public decimal MaxAmount { get; private set; }
    public int MinAge { get; private set; }
    public int MaxAge { get; private set; }
    public decimal MinAnnualIncome { get; private set; }

    /// <summary>Both tenure limits are null for products without a term.</summary>
    public int? MinTenureMonths { get; private set; }
    public int? MaxTenureMonths { get; private set; }
    public bool IsActive { get; private set; }

    public IReadOnlyCollection<ProductDocumentRequirement> DocumentRequirements => _documentRequirements;

    public IReadOnlyList<DocumentType> RequiredDocuments =>
        _documentRequirements.Select(r => r.DocumentType).Order().ToList();

    public static Product Create(ProductDefinition d)
    {
        if (d.MinAmount <= 0 || d.MaxAmount < d.MinAmount)
            throw new DomainException("product_amount_invalid", "Amount range is invalid.");
        if (d.MaxAge < d.MinAge)
            throw new DomainException("product_age_invalid", "Age range is invalid.");

        var product = new Product
        {
            Code = Guard.Required(d.Code, "Code", 20),
            Name = Guard.Required(d.Name, "Name", 100),
            Category = d.Category,
            Tagline = Guard.Required(d.Tagline, "Tagline", 160),
            Description = Guard.Required(d.Description, "Description", 1000),
            IndicativeRate = d.IndicativeRate,
            RateLabel = Guard.Required(d.RateLabel, "Rate label", 60),
            MinAmount = d.MinAmount,
            MaxAmount = d.MaxAmount,
            MinAge = d.MinAge,
            MaxAge = d.MaxAge,
            MinAnnualIncome = d.MinAnnualIncome,
            MinTenureMonths = d.Tenure?.Min,
            MaxTenureMonths = d.Tenure?.Max,
            IsActive = true,
        };
        product._documentRequirements.AddRange(
            d.RequiredDocuments.Distinct().Select(t => new ProductDocumentRequirement(t)));
        return product;
    }

    public void SetActive(bool active) => IsActive = active;

    /// <summary>
    /// Returns every reason the customer cannot apply, rather than failing on the first,
    /// so the user can fix everything in one go. Empty list means eligible.
    /// </summary>
    public IReadOnlyList<string> CheckEligibility(CustomerProfile profile, DateOnly today)
    {
        var problems = new List<string>();
        var age = profile.AgeOn(today);
        if (age < MinAge || age > MaxAge)
            problems.Add($"Applicants must be between {MinAge} and {MaxAge} years old.");
        if (profile.AnnualIncome < MinAnnualIncome)
            problems.Add($"Annual income must be at least {Rupees.Format(MinAnnualIncome)}.");
        return problems;
    }

    public void EnsureTermsAllowed(decimal amount, int? tenureMonths)
    {
        if (amount < MinAmount || amount > MaxAmount)
            throw new DomainException("amount_out_of_range",
                $"Amount must be between {Rupees.Format(MinAmount)} and {Rupees.Format(MaxAmount)}.");

        if (MinTenureMonths is null)
        {
            if (tenureMonths is not null)
                throw new DomainException("tenure_not_applicable", "This product does not take a tenure.");
        }
        else if (tenureMonths is null || tenureMonths < MinTenureMonths || tenureMonths > MaxTenureMonths)
        {
            throw new DomainException("tenure_out_of_range",
                $"Tenure must be between {MinTenureMonths} and {MaxTenureMonths} months.");
        }
    }
}

public sealed class ProductDocumentRequirement
{
    private ProductDocumentRequirement() { }

    internal ProductDocumentRequirement(DocumentType documentType) => DocumentType = documentType;

    public Guid ProductId { get; private set; }
    public DocumentType DocumentType { get; private set; }
}

public sealed record TenureRange(int Min, int Max);

public sealed record ProductDefinition(
    string Code, string Name, ProductCategory Category, string Tagline, string Description,
    decimal IndicativeRate, string RateLabel, decimal MinAmount, decimal MaxAmount,
    int MinAge, int MaxAge, decimal MinAnnualIncome, TenureRange? Tenure,
    IReadOnlyCollection<DocumentType> RequiredDocuments);
