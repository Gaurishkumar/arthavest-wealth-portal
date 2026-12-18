using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using WealthPortal.Application.Abstractions;
using WealthPortal.Application.Common;
using WealthPortal.Domain.Documents;
using WealthPortal.Domain.Notifications;

namespace WealthPortal.Application.Documents;

public sealed record DocumentDto(
    Guid Id, DocumentType Type, DocumentStatus Status, string FileName, string ContentType, long SizeBytes,
    DateTimeOffset UploadedAt, DateTimeOffset? ReviewedAt, string? RejectionReason)
{
    public static DocumentDto From(KycDocument d) => new(
        d.Id, d.Type, d.Status, d.OriginalFileName, d.ContentType, d.SizeBytes,
        d.UploadedAt, d.ReviewedAt, d.RejectionReason);
}

public sealed record DocumentContent(Stream Content, string ContentType, string FileName);

public sealed class DocumentService(
    IAppDbContext db, ICurrentUser user, IDocumentStorage storage, IAuditTrail audit,
    INotifier notifier, TimeProvider clock, ILogger<DocumentService> logger)
{
    public const long MaxSizeBytes = 5 * 1024 * 1024;

    public async Task<IReadOnlyList<DocumentDto>> ListMineAsync(CancellationToken ct)
    {
        var documents = await db.Documents.AsNoTracking()
            .Where(d => d.CustomerId == user.Id && d.IsCurrent)
            .OrderBy(d => d.Type).ToListAsync(ct);
        return documents.Select(DocumentDto.From).ToList();
    }

    public async Task<DocumentDto> UploadAsync(DocumentType type, string fileName, Stream content, CancellationToken ct)
    {
        // Buffer in memory: the cap is 5 MB and the bytes are needed twice (hash and store).
        using var buffer = new MemoryStream();
        await CopyWithLimitAsync(content, buffer, ct);
        var bytes = buffer.GetBuffer().AsMemory(0, (int)buffer.Length);

        var safeName = SanitizeFileName(fileName);
        var contentType = FileSignature.Detect(bytes.Span, safeName)
            ?? throw new InputValidationException("file", "Upload a PDF, PNG or JPEG file.");

        // The key contains nothing from the user, so a crafted file name cannot influence the path.
        var key = $"kyc/{user.Id:N}/{Guid.NewGuid():N}";
        var sha256 = Convert.ToHexString(SHA256.HashData(bytes.Span));

        buffer.Position = 0;
        await storage.SaveAsync(key, buffer, contentType, ct);
        try
        {
            var current = await db.Documents
                .SingleOrDefaultAsync(d => d.CustomerId == user.Id && d.Type == type && d.IsCurrent, ct);
            current?.Supersede();

            var document = KycDocument.Upload(
                user.Id, type, safeName, contentType, bytes.Length, key, sha256, clock.GetUtcNow());
            db.Documents.Add(document);
            audit.Record("document.uploaded", nameof(KycDocument), document.Id, type.ToString());
            await db.SaveChangesAsync(ct);
            return DocumentDto.From(document);
        }
        catch
        {
            // Storage and database cannot share a transaction, so undo the upload by hand.
            await TryDeleteAsync(key);
            throw;
        }
    }

    /// <summary><paramref name="asOfficer"/> comes from the controller's role policy, not from the caller.</summary>
    public async Task<DocumentContent> OpenAsync(Guid id, bool asOfficer, CancellationToken ct)
    {
        var document = await db.Documents
            .SingleOrDefaultAsync(d => d.Id == id && (asOfficer || d.CustomerId == user.Id), ct)
            ?? throw new NotFoundException("Document");
        audit.Record("document.viewed", nameof(KycDocument), id, document.Type.ToString());
        await db.SaveChangesAsync(ct);
        var stream = await storage.OpenReadAsync(document.StorageKey, ct);
        return new DocumentContent(stream, document.ContentType, document.OriginalFileName);
    }

    public async Task<DocumentDto> VerifyAsync(Guid id, CancellationToken ct)
    {
        var document = await FindAsync(id, ct);
        document.Verify(user.Id, clock.GetUtcNow());
        audit.Record("document.verified", nameof(KycDocument), id, document.Type.ToString());
        notifier.Notify(document.CustomerId, NotificationType.DocumentVerified,
            "Document verified", $"Your {Label(document.Type)} has been verified.", "/documents");
        await db.SaveChangesAsync(ct);
        return DocumentDto.From(document);
    }

    public async Task<DocumentDto> RejectAsync(Guid id, string reason, CancellationToken ct)
    {
        var document = await FindAsync(id, ct);
        document.Reject(user.Id, reason, clock.GetUtcNow());
        audit.Record("document.rejected", nameof(KycDocument), id, document.Type.ToString());
        notifier.Notify(document.CustomerId, NotificationType.DocumentRejected,
            "Document needs replacing",
            $"Your {Label(document.Type)} could not be accepted: {document.RejectionReason} Please upload a new file.",
            "/documents");
        await db.SaveChangesAsync(ct);
        return DocumentDto.From(document);
    }

    public static string Label(DocumentType type) => type switch
    {
        DocumentType.IdentityProof => "identity proof",
        DocumentType.AddressProof => "address proof",
        DocumentType.IncomeProof => "income proof",
        _ => "photograph",
    };

    private async Task<KycDocument> FindAsync(Guid id, CancellationToken ct) =>
        await db.Documents.SingleOrDefaultAsync(d => d.Id == id, ct) ?? throw new NotFoundException("Document");

    private static async Task CopyWithLimitAsync(Stream source, MemoryStream target, CancellationToken ct)
    {
        var chunk = new byte[81920];
        int read;
        while ((read = await source.ReadAsync(chunk, ct)) > 0)
        {
            if (target.Length + read > MaxSizeBytes)
                throw new InputValidationException("file", "The file must be 5 MB or smaller.");
            target.Write(chunk, 0, read);
        }
        if (target.Length == 0)
            throw new InputValidationException("file", "The file is empty.");
    }

    private static string SanitizeFileName(string fileName)
    {
        // Path.GetFileName only strips the separators of the current OS, so handle both.
        var name = fileName.Replace('\\', '/').Split('/')[^1];
        var cleaned = new string(name.Where(c => !char.IsControl(c) && !"<>:\"|?*".Contains(c)).ToArray()).Trim();
        if (cleaned.Length == 0) cleaned = "document";
        if (cleaned.Length > 120)
        {
            // Keep the extension when it is a real one; a 130-character "extension" is simply cut.
            var extension = Path.GetExtension(cleaned);
            cleaned = extension.Length <= 5 ? cleaned[..(120 - extension.Length)] + extension : cleaned[..120];
        }
        return cleaned;
    }

    private async Task TryDeleteAsync(string key)
    {
        try
        {
            // A lost connection can hide a commit that did happen. Never delete a file that has its row.
            if (await db.Documents.AsNoTracking().AnyAsync(d => d.StorageKey == key, CancellationToken.None)) return;
            await storage.DeleteAsync(key, CancellationToken.None);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Could not delete orphaned document {StorageKey}", key);
        }
    }
}
