using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using WealthPortal.Domain.Applications;
using WealthPortal.Domain.Customers;
using WealthPortal.Domain.Documents;
using WealthPortal.Domain.Notifications;
using WealthPortal.Domain.Operations;
using WealthPortal.Domain.Products;
using WealthPortal.Domain.Support;
using WealthPortal.Infrastructure.Identity;

namespace WealthPortal.Infrastructure.Persistence;

// One class per table. EF finds them all through ApplyConfigurationsFromAssembly.
// Foreign keys to users use Restrict: deleting a user must never silently delete financial records.

internal sealed class AppUserConfiguration : IEntityTypeConfiguration<AppUser>
{
    public void Configure(EntityTypeBuilder<AppUser> b)
    {
        b.Property(u => u.FullName).HasMaxLength(120);
        b.HasIndex(u => u.NormalizedEmail).IsUnique().HasDatabaseName("EmailIndex")
            .HasFilter("[NormalizedEmail] IS NOT NULL");
    }
}

internal sealed class RefreshTokenConfiguration : IEntityTypeConfiguration<RefreshToken>
{
    public void Configure(EntityTypeBuilder<RefreshToken> b)
    {
        b.Property(t => t.TokenHash).HasMaxLength(64);
        b.HasIndex(t => t.TokenHash).IsUnique();
        b.HasIndex(t => t.FamilyId);
        b.HasIndex(t => t.UserId);
        b.HasOne<AppUser>().WithMany().HasForeignKey(t => t.UserId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class CustomerProfileConfiguration : IEntityTypeConfiguration<CustomerProfile>
{
    public void Configure(EntityTypeBuilder<CustomerProfile> b)
    {
        b.ToTable("CustomerProfiles", t => t.HasCheckConstraint("CK_CustomerProfiles_Income", "[AnnualIncome] >= 0"));
        b.HasKey(p => p.UserId);
        b.Property(p => p.UserId).ValueGeneratedNever(); // shared with the user's key
        b.Property(p => p.FullName).HasMaxLength(120);
        b.Property(p => p.PhoneNumber).HasMaxLength(15);
        b.Property(p => p.TaxIdHash).HasMaxLength(64);
        b.Property(p => p.AddressLine).HasMaxLength(200);
        b.Property(p => p.City).HasMaxLength(80);
        b.Property(p => p.State).HasMaxLength(80);
        b.Property(p => p.PostalCode).HasMaxLength(6);
        b.Property(p => p.RowVersion).IsRowVersion();
        b.Ignore(p => p.MaskedTaxId);
        b.HasIndex(p => p.TaxIdHash).IsUnique();
        b.HasOne<AppUser>().WithOne().HasForeignKey<CustomerProfile>(p => p.UserId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class ProductConfiguration : IEntityTypeConfiguration<Product>
{
    public void Configure(EntityTypeBuilder<Product> b)
    {
        b.ToTable("Products", t => t.HasCheckConstraint("CK_Products_Amounts", "[MinAmount] > 0 AND [MaxAmount] >= [MinAmount]"));
        b.Property(p => p.Code).HasMaxLength(20);
        b.HasIndex(p => p.Code).IsUnique();
        b.Property(p => p.Name).HasMaxLength(100);
        b.Property(p => p.Tagline).HasMaxLength(160);
        b.Property(p => p.Description).HasMaxLength(1000);
        b.Property(p => p.RateLabel).HasMaxLength(60);
        b.Property(p => p.IndicativeRate).HasPrecision(5, 2);
        b.Ignore(p => p.RequiredDocuments);
        b.HasMany(p => p.DocumentRequirements).WithOne().HasForeignKey(r => r.ProductId);
    }
}

internal sealed class ProductDocumentRequirementConfiguration : IEntityTypeConfiguration<ProductDocumentRequirement>
{
    public void Configure(EntityTypeBuilder<ProductDocumentRequirement> b)
    {
        b.ToTable("ProductDocumentRequirements");
        b.HasKey(r => new { r.ProductId, r.DocumentType });
    }
}

internal sealed class KycDocumentConfiguration : IEntityTypeConfiguration<KycDocument>
{
    public void Configure(EntityTypeBuilder<KycDocument> b)
    {
        b.ToTable("KycDocuments", t => t.HasCheckConstraint("CK_KycDocuments_Size", "[SizeBytes] > 0"));
        b.Property(d => d.OriginalFileName).HasMaxLength(200);
        b.Property(d => d.ContentType).HasMaxLength(50);
        b.Property(d => d.StorageKey).HasMaxLength(150);
        b.Property(d => d.Sha256).HasMaxLength(64);
        b.Property(d => d.RejectionReason).HasMaxLength(500);
        b.Property(d => d.RowVersion).IsRowVersion();
        b.HasIndex(d => d.StorageKey).IsUnique();
        // At most one current document of each type per customer.
        b.HasIndex(d => new { d.CustomerId, d.Type }).IsUnique().HasFilter("[IsCurrent] = 1")
            .HasDatabaseName("UX_KycDocuments_Current");
        b.HasIndex(d => d.Status);
        b.HasOne<AppUser>().WithMany().HasForeignKey(d => d.CustomerId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<AppUser>().WithMany().HasForeignKey(d => d.ReviewedById).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class ProductApplicationConfiguration : IEntityTypeConfiguration<ProductApplication>
{
    public void Configure(EntityTypeBuilder<ProductApplication> b)
    {
        b.ToTable("ProductApplications", t => t.HasCheckConstraint("CK_ProductApplications_Amount", "[Amount] > 0"));
        b.Property(a => a.ReferenceNumber).HasMaxLength(20);
        b.Property(a => a.Purpose).HasMaxLength(300);
        b.Property(a => a.DecisionReason).HasMaxLength(500);
        b.Property(a => a.RowVersion).IsRowVersion();
        b.HasIndex(a => a.ReferenceNumber).IsUnique();
        // One open application per customer and product. Finished ones do not count.
        b.HasIndex(a => new { a.CustomerId, a.ProductId }).IsUnique()
            .HasFilter("[Status] IN ('Draft', 'Submitted', 'UnderReview', 'InfoRequired')")
            .HasDatabaseName("UX_ProductApplications_Open");
        b.HasIndex(a => new { a.Status, a.SubmittedAt });      // officer queue
        b.HasIndex(a => new { a.CustomerId, a.UpdatedAt });    // customer list
        b.HasOne(a => a.Product).WithMany().HasForeignKey(a => a.ProductId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<AppUser>().WithMany().HasForeignKey(a => a.CustomerId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<AppUser>().WithMany().HasForeignKey(a => a.AssignedOfficerId).OnDelete(DeleteBehavior.Restrict);
        b.HasMany(a => a.History).WithOne().HasForeignKey(h => h.ApplicationId);
    }
}

internal sealed class ApplicationStatusChangeConfiguration : IEntityTypeConfiguration<ApplicationStatusChange>
{
    public void Configure(EntityTypeBuilder<ApplicationStatusChange> b)
    {
        b.ToTable("ApplicationStatusChanges");
        b.Property(h => h.Note).HasMaxLength(500);
        b.HasOne<AppUser>().WithMany().HasForeignKey(h => h.ChangedById).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class TicketConfiguration : IEntityTypeConfiguration<Ticket>
{
    public void Configure(EntityTypeBuilder<Ticket> b)
    {
        b.ToTable("Tickets");
        b.Property(t => t.ReferenceNumber).HasMaxLength(20);
        b.Property(t => t.Subject).HasMaxLength(150);
        b.Property(t => t.RowVersion).IsRowVersion();
        b.HasIndex(t => t.ReferenceNumber).IsUnique();
        b.HasIndex(t => new { t.Status, t.UpdatedAt });
        b.HasIndex(t => new { t.CustomerId, t.UpdatedAt });
        b.HasIndex(t => t.AssignedAgentId);
        b.HasOne<AppUser>().WithMany().HasForeignKey(t => t.CustomerId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<AppUser>().WithMany().HasForeignKey(t => t.AssignedAgentId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne<ProductApplication>().WithMany().HasForeignKey(t => t.ApplicationId).OnDelete(DeleteBehavior.Restrict);
        b.HasMany(t => t.Messages).WithOne().HasForeignKey(m => m.TicketId);
        b.HasMany(t => t.Analyses).WithOne().HasForeignKey(a => a.TicketId);
    }
}

internal sealed class TicketMessageConfiguration : IEntityTypeConfiguration<TicketMessage>
{
    public void Configure(EntityTypeBuilder<TicketMessage> b)
    {
        b.ToTable("TicketMessages");
        b.Property(m => m.Body).HasMaxLength(4000);
        b.HasIndex(m => new { m.TicketId, m.SentAt });
        b.HasOne<AppUser>().WithMany().HasForeignKey(m => m.AuthorId).OnDelete(DeleteBehavior.Restrict);
    }
}

internal sealed class TicketAnalysisConfiguration : IEntityTypeConfiguration<TicketAnalysis>
{
    public void Configure(EntityTypeBuilder<TicketAnalysis> b)
    {
        b.ToTable("TicketAnalyses");
        b.Property(a => a.InputHash).HasMaxLength(64);
        b.Property(a => a.Summary).HasMaxLength(1000);
        b.Property(a => a.SentimentReason).HasMaxLength(400);
        b.Property(a => a.SuggestedResponse).HasMaxLength(4000);
        b.Property(a => a.Provider).HasMaxLength(100);
        b.Property(a => a.SentimentScore).HasPrecision(3, 2);
        b.HasIndex(a => new { a.TicketId, a.InputHash });
        b.HasIndex(a => new { a.TicketId, a.CreatedAt });
        // Small lists that are only ever read together with the row: JSON columns instead of child tables.
        b.OwnsMany(a => a.NextActions, n => n.ToJson());
    }
}

internal sealed class NotificationConfiguration : IEntityTypeConfiguration<Notification>
{
    public void Configure(EntityTypeBuilder<Notification> b)
    {
        b.ToTable("Notifications");
        b.Property(n => n.Title).HasMaxLength(150);
        b.Property(n => n.Body).HasMaxLength(1000);
        b.Property(n => n.Link).HasMaxLength(200);
        b.HasIndex(n => new { n.UserId, n.CreatedAt });
        b.HasIndex(n => n.UserId).HasFilter("[ReadAt] IS NULL").HasDatabaseName("IX_Notifications_Unread");
        b.HasOne<AppUser>().WithMany().HasForeignKey(n => n.UserId).OnDelete(DeleteBehavior.Cascade);
    }
}

internal sealed class OutboxMessageConfiguration : IEntityTypeConfiguration<OutboxMessage>
{
    public void Configure(EntityTypeBuilder<OutboxMessage> b)
    {
        b.ToTable("OutboxMessages");
        b.Property(m => m.Type).HasMaxLength(50);
        b.Property(m => m.LastError).HasMaxLength(500);
        b.HasIndex(m => new { m.AvailableAt, m.CreatedAt }).HasFilter("[Status] = 'Pending'")
            .HasDatabaseName("IX_OutboxMessages_Pending");
    }
}

internal sealed class AuditEntryConfiguration : IEntityTypeConfiguration<AuditEntry>
{
    public void Configure(EntityTypeBuilder<AuditEntry> b)
    {
        // The trigger (created in the migration) refuses UPDATE and DELETE.
        b.ToTable("AuditEntries", t => t.HasTrigger("TR_AuditEntries_AppendOnly"));
        b.Property(a => a.Action).HasMaxLength(60);
        b.Property(a => a.EntityType).HasMaxLength(60);
        b.Property(a => a.EntityId).HasMaxLength(40);
        b.Property(a => a.Details).HasMaxLength(1000);
        b.Property(a => a.IpAddress).HasMaxLength(45);
        b.Property(a => a.CorrelationId).HasMaxLength(64);
        b.HasIndex(a => a.EntityId);
        b.HasIndex(a => a.Action);
    }
}
