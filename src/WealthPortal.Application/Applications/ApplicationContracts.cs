using System.ComponentModel.DataAnnotations;
using WealthPortal.Application.Common;
using WealthPortal.Application.Documents;
using WealthPortal.Application.Profiles;
using WealthPortal.Domain.Applications;
using WealthPortal.Domain.Documents;
using WealthPortal.Domain.Products;

namespace WealthPortal.Application.Applications;

public sealed record CreateApplicationRequest(
    Guid ProductId,
    [AmountRange(1)] decimal Amount,
    [Range(1, 600)] int? TenureMonths,
    [StringLength(300)] string? Purpose);

public sealed record UpdateApplicationRequest(
    [AmountRange(1)] decimal Amount,
    [Range(1, 600)] int? TenureMonths,
    [StringLength(300)] string? Purpose);

/// <summary>Officer actions carry the row version they were looking at, so a stale screen cannot decide.</summary>
public sealed record ApproveRequest([Required] byte[] RowVersion, [StringLength(500)] string? Note);

public sealed record ReasonRequest(
    [Required] byte[] RowVersion,
    [Required, StringLength(500, MinimumLength = 5)] string Reason);

public sealed record ApplicationListItem(
    Guid Id, string ReferenceNumber, string ProductName, ProductCategory Category, decimal Amount,
    int? TenureMonths, ApplicationStatus Status, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt,
    DateTimeOffset? SubmittedAt);

public sealed record TimelineEntry(
    ApplicationStatus? From, ApplicationStatus To, string ChangedBy, string? Note, DateTimeOffset At);

public sealed record RequiredDocumentState(DocumentType Type, DocumentDto? Document);

public sealed record ApplicationDetail(
    Guid Id, string ReferenceNumber, Guid ProductId, string ProductName, ProductCategory Category,
    decimal MinAmount, decimal MaxAmount, int? MinTenureMonths, int? MaxTenureMonths,
    decimal Amount, int? TenureMonths, string? Purpose, ApplicationStatus Status, string? DecisionReason,
    DateTimeOffset CreatedAt, DateTimeOffset? SubmittedAt, DateTimeOffset? DecidedAt, byte[] RowVersion,
    IReadOnlyList<RequiredDocumentState> RequiredDocuments, IReadOnlyList<TimelineEntry> Timeline);

public sealed record ReviewListItem(
    Guid Id, string ReferenceNumber, string CustomerName, string ProductName, ProductCategory Category,
    decimal Amount, ApplicationStatus Status, Guid? AssignedOfficerId, string? AssignedOfficerName,
    DateTimeOffset? SubmittedAt);

public sealed record ReviewDetail(
    ApplicationDetail Application, ProfileDto Customer, string CustomerEmail,
    Guid? AssignedOfficerId, string? AssignedOfficerName, IReadOnlyList<string> EligibilityProblems);

public sealed record ReviewSummary(int Submitted, int MyReviews, int AwaitingCustomer, int DecidedLast7Days);
