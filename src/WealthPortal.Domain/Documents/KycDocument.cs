using WealthPortal.Domain.Common;

namespace WealthPortal.Domain.Documents;

public enum DocumentType { IdentityProof, AddressProof, IncomeProof, Photograph }

public enum DocumentStatus { Pending, Verified, Rejected }

/// <summary>
/// Metadata of one uploaded KYC file. The bytes live in object storage under <see cref="StorageKey"/>.
/// Uploading again creates a new row and marks the old one not current, so history is never lost.
/// </summary>
public sealed class KycDocument
{
    private KycDocument() { }

    public Guid Id { get; private set; }
    public Guid CustomerId { get; private set; }
    public DocumentType Type { get; private set; }
    public DocumentStatus Status { get; private set; }
    public bool IsCurrent { get; private set; }
    public string OriginalFileName { get; private set; } = "";
    public string ContentType { get; private set; } = "";
    public long SizeBytes { get; private set; }
    public string StorageKey { get; private set; } = "";
    public string Sha256 { get; private set; } = "";
    public DateTimeOffset UploadedAt { get; private set; }
    public Guid? ReviewedById { get; private set; }
    public DateTimeOffset? ReviewedAt { get; private set; }
    public string? RejectionReason { get; private set; }
    public byte[] RowVersion { get; private set; } = [];

    public static KycDocument Upload(
        Guid customerId, DocumentType type, string originalFileName, string contentType,
        long sizeBytes, string storageKey, string sha256, DateTimeOffset now) => new()
        {
            CustomerId = customerId,
            Type = type,
            Status = DocumentStatus.Pending,
            IsCurrent = true,
            OriginalFileName = Guard.Required(originalFileName, "File name", 200),
            ContentType = contentType,
            SizeBytes = sizeBytes,
            StorageKey = storageKey,
            Sha256 = sha256,
            UploadedAt = now,
        };

    public void Supersede() => IsCurrent = false;

    public void Verify(Guid officerId, DateTimeOffset now)
    {
        EnsureReviewable();
        Status = DocumentStatus.Verified;
        MarkReviewed(officerId, now);
    }

    public void Reject(Guid officerId, string? reason, DateTimeOffset now)
    {
        EnsureReviewable();
        RejectionReason = Guard.Required(reason, "Rejection reason", 500);
        Status = DocumentStatus.Rejected;
        MarkReviewed(officerId, now);
    }

    private void EnsureReviewable()
    {
        if (!IsCurrent)
            throw new DomainException("document_superseded", "This document was replaced by a newer upload.");
        if (Status != DocumentStatus.Pending)
            throw new DomainException("document_already_reviewed", "This document has already been reviewed.");
    }

    private void MarkReviewed(Guid officerId, DateTimeOffset now)
    {
        ReviewedById = officerId;
        ReviewedAt = now;
    }
}
