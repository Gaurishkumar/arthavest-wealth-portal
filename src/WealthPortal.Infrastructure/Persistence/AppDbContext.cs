using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using WealthPortal.Application.Abstractions;
using WealthPortal.Domain.Applications;
using WealthPortal.Domain.Customers;
using WealthPortal.Domain.Documents;
using WealthPortal.Domain.Notifications;
using WealthPortal.Domain.Operations;
using WealthPortal.Domain.Products;
using WealthPortal.Domain.Support;
using WealthPortal.Infrastructure.Identity;
using WealthPortal.Infrastructure.Security;

namespace WealthPortal.Infrastructure.Persistence;

public sealed class AppDbContext(DbContextOptions<AppDbContext> options, FieldProtector protector)
    : IdentityDbContext<AppUser, IdentityRole<Guid>, Guid>(options), IAppDbContext
{
    public const string ApplicationNumberSequence = "ApplicationNumbers";
    public const string TicketNumberSequence = "TicketNumbers";

    public DbSet<CustomerProfile> Profiles => Set<CustomerProfile>();
    public DbSet<Product> Products => Set<Product>();
    public DbSet<KycDocument> Documents => Set<KycDocument>();
    public DbSet<ProductApplication> Applications => Set<ProductApplication>();
    public DbSet<Ticket> Tickets => Set<Ticket>();
    public DbSet<TicketMessage> TicketMessages => Set<TicketMessage>();
    public DbSet<TicketAnalysis> TicketAnalyses => Set<TicketAnalysis>();
    public DbSet<Notification> Notifications => Set<Notification>();
    public DbSet<OutboxMessage> OutboxMessages => Set<OutboxMessage>();
    public DbSet<AuditEntry> AuditEntries => Set<AuditEntry>();
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();

    public void ExpectRowVersion(ProductApplication application, byte[] rowVersion) =>
        Entry(application).Property(a => a.RowVersion).OriginalValue = rowVersion;

    protected override void ConfigureConventions(ModelConfigurationBuilder builder)
    {
        // Applies to every enum and decimal in the model, so no entity can forget it.
        builder.Properties<Enum>().HaveConversion<string>().HaveMaxLength(30);
        builder.Properties<decimal>().HavePrecision(18, 2);
    }

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);
        builder.HasSequence<int>(ApplicationNumberSequence).StartsAt(1);
        builder.HasSequence<int>(TicketNumberSequence).StartsAt(1);
        builder.ApplyConfigurationsFromAssembly(typeof(AppDbContext).Assembly);

        // Needs a runtime service (the encryption key), so it cannot live in a configuration class.
        builder.Entity<CustomerProfile>().Property(p => p.TaxId)
            .HasColumnName("TaxIdEncrypted")
            .HasMaxLength(200)
            .HasConversion(plain => protector.Encrypt(plain), stored => protector.Decrypt(stored));
    }
}
