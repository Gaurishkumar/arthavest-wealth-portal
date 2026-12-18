using WealthPortal.Domain.Common;
using WealthPortal.Domain.Customers;
using WealthPortal.Domain.Documents;
using WealthPortal.Domain.Products;

namespace WealthPortal.Domain.Applications;

/// <summary>
/// A customer's request for a product. Setters are private, so the status can only change
/// through the methods below, and every change goes through <see cref="MoveTo"/>,
/// which checks the state machine and records history.
/// </summary>
public sealed class ProductApplication
{
    private readonly List<ApplicationStatusChange> _history = [];

    private ProductApplication() { }

    public Guid Id { get; private set; }
    public string ReferenceNumber { get; private set; } = "";
    public Guid CustomerId { get; private set; }
    public Guid ProductId { get; private set; }
    public Product Product { get; private set; } = null!;
    public decimal Amount { get; private set; }
    public int? TenureMonths { get; private set; }
    public string? Purpose { get; private set; }
    public ApplicationStatus Status { get; private set; }
    public Guid? AssignedOfficerId { get; private set; }
    public string? DecisionReason { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }
    public DateTimeOffset? SubmittedAt { get; private set; }
    public DateTimeOffset? DecidedAt { get; private set; }
    public byte[] RowVersion { get; private set; } = [];

    public IReadOnlyCollection<ApplicationStatusChange> History => _history;

    public static ProductApplication CreateDraft(
        string referenceNumber, Guid customerId, Product product,
        decimal amount, int? tenureMonths, string? purpose, DateTimeOffset now)
    {
        if (!product.IsActive)
            throw new DomainException("product_inactive", "This product is not open for applications.");
        product.EnsureTermsAllowed(amount, tenureMonths);

        var application = new ProductApplication
        {
            ReferenceNumber = referenceNumber,
            CustomerId = customerId,
            ProductId = product.Id,
            Product = product,
            Amount = amount,
            TenureMonths = tenureMonths,
            Purpose = CleanPurpose(purpose),
            Status = ApplicationStatus.Draft,
            CreatedAt = now,
            UpdatedAt = now,
        };
        application._history.Add(new ApplicationStatusChange(null, ApplicationStatus.Draft, customerId, null, now));
        return application;
    }

    public void EditTerms(decimal amount, int? tenureMonths, string? purpose, DateTimeOffset now)
    {
        if (Status is not (ApplicationStatus.Draft or ApplicationStatus.InfoRequired))
            throw new DomainException("application_locked", "A submitted application can no longer be edited.");
        Product.EnsureTermsAllowed(amount, tenureMonths);
        Amount = amount;
        TenureMonths = tenureMonths;
        Purpose = CleanPurpose(purpose);
        UpdatedAt = now;
    }

    public void Submit(CustomerProfile profile, IReadOnlyCollection<KycDocument> currentDocuments, DateTimeOffset now)
    {
        if (!Product.IsActive)
            throw new DomainException("product_inactive", "This product is not open for applications.");

        EnsureEligible(profile, now);

        // A rejected document counts as missing: the customer must replace it first.
        var missing = Product.RequiredDocuments
            .Where(type => !currentDocuments.Any(d => d.Type == type && d.IsCurrent && d.Status != DocumentStatus.Rejected))
            .ToList();
        if (missing.Count > 0)
            throw new DomainException("documents_missing",
                $"Upload these documents before submitting: {string.Join(", ", missing.Select(Describe))}.");

        MoveTo(ApplicationStatus.Submitted, CustomerId, null, now);
        SubmittedAt = now;
    }

    public void Withdraw(DateTimeOffset now) => MoveTo(ApplicationStatus.Withdrawn, CustomerId, null, now);

    /// <summary>Takes a submitted application, or takes over one already under review by a colleague.</summary>
    public void AssignTo(Guid officerId, DateTimeOffset now)
    {
        if (Status == ApplicationStatus.UnderReview)
        {
            if (AssignedOfficerId == officerId) return;
            AssignedOfficerId = officerId;
            UpdatedAt = now;
            _history.Add(new ApplicationStatusChange(Status, Status, officerId, "Review reassigned", now));
            return;
        }
        MoveTo(ApplicationStatus.UnderReview, officerId, null, now);
        AssignedOfficerId = officerId;
    }

    public void RequestInfo(Guid officerId, string? message, DateTimeOffset now)
    {
        EnsureAssignedTo(officerId);
        MoveTo(ApplicationStatus.InfoRequired, officerId, Guard.Required(message, "Message to customer", 500), now);
    }

    public void Approve(
        Guid officerId, CustomerProfile profile, IReadOnlyCollection<KycDocument> currentDocuments,
        string? note, DateTimeOffset now)
    {
        EnsureAssignedTo(officerId);
        // The customer may have changed income or date of birth since submitting.
        EnsureEligible(profile, now);
        var unverified = Product.RequiredDocuments
            .Where(type => !currentDocuments.Any(d => d.Type == type && d.IsCurrent && d.Status == DocumentStatus.Verified))
            .ToList();
        if (unverified.Count > 0)
            throw new DomainException("documents_unverified",
                $"Verify these documents before approving: {string.Join(", ", unverified.Select(Describe))}.");

        var reason = string.IsNullOrWhiteSpace(note) ? null : Guard.Required(note, "Note", 500);
        MoveTo(ApplicationStatus.Approved, officerId, reason, now);
        DecisionReason = reason;
        DecidedAt = now;
    }

    public void Reject(Guid officerId, string? reason, DateTimeOffset now)
    {
        EnsureAssignedTo(officerId);
        var cleaned = Guard.Required(reason, "Rejection reason", 500);
        MoveTo(ApplicationStatus.Rejected, officerId, cleaned, now);
        DecisionReason = cleaned;
        DecidedAt = now;
    }

    private void EnsureEligible(CustomerProfile profile, DateTimeOffset now)
    {
        var problems = Product.CheckEligibility(profile, DateOnly.FromDateTime(now.UtcDateTime));
        if (problems.Count > 0)
            throw new DomainException("not_eligible", string.Join(" ", problems));
    }

    private void EnsureAssignedTo(Guid officerId)
    {
        if (Status == ApplicationStatus.UnderReview && AssignedOfficerId != officerId)
            throw new DomainException("not_assigned", "Assign this application to yourself before deciding it.");
    }

    private void MoveTo(ApplicationStatus next, Guid actorId, string? note, DateTimeOffset now)
    {
        if (!Status.CanMoveTo(next))
            throw new DomainException("invalid_transition",
                $"An application that is {Describe(Status)} cannot become {Describe(next)}.");
        _history.Add(new ApplicationStatusChange(Status, next, actorId, note, now));
        Status = next;
        UpdatedAt = now;
    }

    private static string? CleanPurpose(string? purpose) =>
        string.IsNullOrWhiteSpace(purpose) ? null : Guard.Required(purpose, "Purpose", 300);

    private static string Describe(DocumentType type) => type switch
    {
        DocumentType.IdentityProof => "identity proof",
        DocumentType.AddressProof => "address proof",
        DocumentType.IncomeProof => "income proof",
        _ => type.ToString().ToLowerInvariant(),
    };

    private static string Describe(ApplicationStatus status) => status switch
    {
        ApplicationStatus.UnderReview => "under review",
        ApplicationStatus.InfoRequired => "waiting for information",
        _ => status.ToString().ToLowerInvariant(),
    };
}

/// <summary>One immutable line of an application's timeline.</summary>
public sealed class ApplicationStatusChange
{
    private ApplicationStatusChange() { }

    internal ApplicationStatusChange(
        ApplicationStatus? from, ApplicationStatus to, Guid changedById, string? note, DateTimeOffset at)
    {
        FromStatus = from;
        ToStatus = to;
        ChangedById = changedById;
        Note = note;
        ChangedAt = at;
    }

    public long Id { get; private set; }
    public Guid ApplicationId { get; private set; }
    public ApplicationStatus? FromStatus { get; private set; }
    public ApplicationStatus ToStatus { get; private set; }
    public Guid ChangedById { get; private set; }
    public string? Note { get; private set; }
    public DateTimeOffset ChangedAt { get; private set; }
}
