using System.Text.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using WealthBank.Domain.Entities;
using WealthBank.Infrastructure.Identity;

namespace WealthBank.Infrastructure.Persistence;

/// <summary>
/// The single EF Core DbContext for the whole app. This is the ONLY place
/// allowed to talk to PostgreSQL directly - controllers and Application-layer
/// use cases never reference this type, only through interfaces defined in
/// WealthBank.Application (e.g. IIdentityService). That's what keeps
/// Infrastructure swappable (e.g. for tests) without touching business logic.
///
/// Extends IdentityDbContext rather than plain DbContext: this gives us the
/// standard Identity tables (users, roles, role assignments, etc.) for free,
/// using our own ApplicationUser (Guid keys, matching every other entity in
/// this app instead of Identity's default string GUID-as-text keys).
/// </summary>
public sealed class AppDbContext(DbContextOptions<AppDbContext> options)
    : IdentityDbContext<ApplicationUser, IdentityRole<Guid>, Guid>(options)
{
    public DbSet<CustomerProfile> CustomerProfiles => Set<CustomerProfile>();

    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();

    public DbSet<KycDocument> KycDocuments => Set<KycDocument>();

    public DbSet<KycAccessRequest> KycAccessRequests => Set<KycAccessRequest>();

    public DbSet<Product> Products => Set<Product>();

    public DbSet<ProductApplication> Applications => Set<ProductApplication>();

    public DbSet<ApplicationDocument> ApplicationDocuments => Set<ApplicationDocument>();

    public DbSet<ApplicationAccessRequest> ApplicationAccessRequests => Set<ApplicationAccessRequest>();

    public DbSet<Notification> Notifications => Set<Notification>();

    public DbSet<Ticket> Tickets => Set<Ticket>();

    public DbSet<StaffProfile> StaffProfiles => Set<StaffProfile>();

    public DbSet<AuditLogEntry> AuditLogEntries => Set<AuditLogEntry>();

    public DbSet<AiInsight> AiInsights => Set<AiInsight>();

    public DbSet<AiFeedback> AiFeedbacks => Set<AiFeedback>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder); // must run first - configures the Identity tables

        // APP-06/BR-11: one row per year in application_reference_counters
        // (created via raw SQL in the AddReferenceCounterPerYear migration,
        // not an EF-mapped entity), incremented with an atomic upsert in
        // ApplicationService so numbers reset to 1 each year without racing
        // under concurrent submits.

        builder.Entity<CustomerProfile>(entity =>
        {
            entity.HasKey(c => c.Id);
            entity.Property(c => c.FullName).HasMaxLength(200).IsRequired();
            entity.Property(c => c.MobileNumber).HasMaxLength(20).IsRequired();
            entity.Property(c => c.Nationality).HasMaxLength(100);
            entity.Property(c => c.EmployerName).HasMaxLength(200);
            entity.Property(c => c.AnnualIncome).HasColumnType("numeric(18,2)");

            // GovId ciphertext varies in length (Data Protection adds its
            // own overhead on top of the raw ID) - 1024 is generous headroom,
            // not a measured minimum.
            entity.Property(c => c.GovIdCiphertext).HasMaxLength(1024);
            entity.Property(c => c.GovIdHash).HasMaxLength(64); // hex SHA-256/HMAC output is always 64 chars
            entity.Property(c => c.GovIdMasked).HasMaxLength(64);

            // PROF-08: enforced at the database level too, not just the
            // application-level check in ProfileService - belt and
            // suspenders against a race between two concurrent requests.
            // Partial (WHERE NOT NULL): a profile with no gov ID yet must
            // not collide with every other profile that also has none.
            entity.HasIndex(c => c.GovIdHash).IsUnique().HasFilter("gov_id_hash IS NOT NULL");

            // Address is a value object, not its own entity - OwnsOne maps
            // it into CustomerProfile's own table with a column prefix,
            // instead of a separate table with a foreign key.
            entity.OwnsOne(c => c.CurrentAddress, address =>
            {
                address.Property(a => a.Street).HasColumnName("current_street").HasMaxLength(200);
                address.Property(a => a.City).HasColumnName("current_city").HasMaxLength(100);
                address.Property(a => a.State).HasColumnName("current_state").HasMaxLength(100);
                address.Property(a => a.PostalCode).HasColumnName("current_postal_code").HasMaxLength(20);
                address.Property(a => a.Country).HasColumnName("current_country").HasMaxLength(100);
            });
            entity.OwnsOne(c => c.PermanentAddress, address =>
            {
                address.Property(a => a.Street).HasColumnName("permanent_street").HasMaxLength(200);
                address.Property(a => a.City).HasColumnName("permanent_city").HasMaxLength(100);
                address.Property(a => a.State).HasColumnName("permanent_state").HasMaxLength(100);
                address.Property(a => a.PostalCode).HasColumnName("permanent_postal_code").HasMaxLength(20);
                address.Property(a => a.Country).HasColumnName("permanent_country").HasMaxLength(100);
            });

            // One profile per Identity user - enforced at the database level,
            // not just assumed by application code.
            entity.HasIndex(c => c.UserId).IsUnique();
        });

        builder.Entity<RefreshToken>(entity =>
        {
            entity.HasKey(t => t.Id);
            entity.Property(t => t.TokenHash).HasMaxLength(512).IsRequired();

            // Looked up by hash on every /auth/refresh call - needs an index
            // to stay fast as the table grows.
            entity.HasIndex(t => t.TokenHash).IsUnique();

            // Reuse-detection revokes "every active token in this family" -
            // needs to be a fast lookup too.
            entity.HasIndex(t => t.FamilyId);

            entity.HasIndex(t => t.UserId);
        });

        builder.Entity<KycDocument>(entity =>
        {
            entity.HasKey(d => d.Id);
            entity.Property(d => d.StorageKey).HasMaxLength(512).IsRequired();
            entity.Property(d => d.ContentType).HasMaxLength(100).IsRequired();
            entity.Property(d => d.RejectionComment).HasMaxLength(1000);

            // GetStatusAsync/the queue both filter on exactly this shape.
            entity.HasIndex(d => new { d.CustomerUserId, d.IsCurrent });

            // At most one CURRENT document per (customer, type) - a
            // re-upload must supersede the old one (MarkSuperseded), never
            // leave two active at once. Partial: old, superseded rows
            // (IsCurrent = false) are exempt, since there can be many of
            // those for the same slot over time.
            entity.HasIndex(d => new { d.CustomerUserId, d.DocumentType })
                .IsUnique()
                .HasFilter("is_current = true");
        });

        builder.Entity<KycAccessRequest>(entity =>
        {
            entity.HasKey(r => r.Id);
            entity.Property(r => r.DecisionNote).HasMaxLength(1000);

            // The officer-facing queue and the admin's "pending requests
            // routed to me" view both filter on exactly these shapes.
            entity.HasIndex(r => new { r.CustomerUserId, r.RequestedByOfficerUserId, r.Status });
            entity.HasIndex(r => new { r.RoutedToAdminUserId, r.Status });
        });

        builder.Entity<ApplicationAccessRequest>(entity =>
        {
            entity.HasKey(r => r.Id);
            entity.Property(r => r.DecisionNote).HasMaxLength(1000);
            entity.HasIndex(r => new { r.ApplicationId, r.RequestedByOfficerUserId, r.Status });
            entity.HasIndex(r => new { r.RoutedToAdminUserId, r.Status });
        });

        var jsonStringListComparer = new ValueComparer<List<string>>(
            (a, b) => (a ?? new List<string>()).SequenceEqual(b ?? new List<string>()),
            v => v.Aggregate(0, (hash, item) => HashCode.Combine(hash, item.GetHashCode())),
            v => v.ToList());

        builder.Entity<Product>(entity =>
        {
            entity.HasKey(p => p.Id);
            entity.Property(p => p.Code).HasMaxLength(20).IsRequired();
            entity.Property(p => p.Name).HasMaxLength(200).IsRequired();
            entity.Property(p => p.Description).HasMaxLength(2000).IsRequired();
            entity.Property(p => p.MinAnnualIncome).HasColumnType("numeric(18,2)");

            // Both lists are seed-only, never queried by content - a plain
            // JSON string column is simpler than a second table for either.
            entity.Property(p => p.Features)
                .HasConversion(
                    v => JsonSerializer.Serialize(v, (JsonSerializerOptions?)null),
                    v => JsonSerializer.Deserialize<List<string>>(v, (JsonSerializerOptions?)null) ?? new List<string>())
                .Metadata.SetValueComparer(jsonStringListComparer);

            entity.Property(p => p.RequiredProductDocuments)
                .HasConversion(
                    v => JsonSerializer.Serialize(v.Select(d => d.ToString()).ToList(), (JsonSerializerOptions?)null),
                    v => (JsonSerializer.Deserialize<List<string>>(v, (JsonSerializerOptions?)null) ?? new List<string>())
                        .Select(s => Enum.Parse<ProductDocumentType>(s))
                        .ToList())
                .Metadata.SetValueComparer(new ValueComparer<List<ProductDocumentType>>(
                    (a, b) => (a ?? new List<ProductDocumentType>()).SequenceEqual(b ?? new List<ProductDocumentType>()),
                    v => v.Aggregate(0, (hash, item) => HashCode.Combine(hash, item)),
                    v => v.ToList()));

            entity.HasIndex(p => p.Code).IsUnique();
        });

        builder.Entity<ProductApplication>(entity =>
        {
            entity.HasKey(a => a.Id);
            entity.Property(a => a.ReferenceNumber).HasMaxLength(30);
            entity.Property(a => a.ProductCode).HasMaxLength(20).IsRequired();
            entity.Property(a => a.ExtraFieldsJson).HasColumnType("text");
            entity.Property(a => a.ProfileSnapshotJson).HasColumnType("text");

            // APP-07's "one active application per product" check and
            // APP-09's "My Applications" list both filter on exactly this shape.
            entity.HasIndex(a => new { a.CustomerUserId, a.ProductCode });

            entity.HasIndex(a => a.ReferenceNumber).IsUnique().HasFilter("reference_number IS NOT NULL");

            // BO-01's work queue filters/sorts on exactly these.
            entity.HasIndex(a => a.Status);
            entity.HasIndex(a => a.AssignedOfficerUserId);

            // History as an OWNED collection, not a plain HasMany/WithOne:
            // owned collections are always loaded automatically with their
            // owner (no explicit .Include() needed) and their Added/Modified
            // state is derived from the owner's, not inferred from each
            // child's own key value. A plain HasMany/WithOne here would
            // mis-track new entries as "Modified" instead of "Added" (their
            // Guid Id is already non-default by the time EF ever sees them,
            // since Domain assigns it in the constructor) and SaveChanges
            // would throw DbUpdateConcurrencyException trying to UPDATE a
            // row that was never inserted.
            entity.Navigation(nameof(ProductApplication.History)).UsePropertyAccessMode(PropertyAccessMode.Field);
            entity.OwnsMany(a => a.History, history =>
            {
                history.ToTable("application_status_history");
                history.WithOwner().HasForeignKey(h => h.ApplicationId);
                history.HasKey(h => h.Id);
                history.Property(h => h.Id).ValueGeneratedNever();
                history.Property(h => h.CustomerVisibleComment).HasMaxLength(1000);
                history.Property(h => h.InternalNote).HasMaxLength(1000);
            });
        });

        builder.Entity<ApplicationDocument>(entity =>
        {
            entity.HasKey(d => d.Id);
            entity.Property(d => d.StorageKey).HasMaxLength(512).IsRequired();
            entity.Property(d => d.ContentType).HasMaxLength(100).IsRequired();
            entity.Property(d => d.RejectionComment).HasMaxLength(1000);

            entity.HasIndex(d => new { d.ApplicationId, d.IsCurrent });

            // Same "at most one CURRENT document per slot" rule as KycDocument.
            entity.HasIndex(d => new { d.ApplicationId, d.DocumentType })
                .IsUnique()
                .HasFilter("is_current = true");
        });

        builder.Entity<Notification>(entity =>
        {
            entity.HasKey(n => n.Id);
            entity.Property(n => n.Title).HasMaxLength(200).IsRequired();
            entity.Property(n => n.Body).HasMaxLength(1000).IsRequired();
            entity.Property(n => n.Link).HasMaxLength(200);

            // NOTIF-01's bell icon: "my notifications, unread first" and "my unread count" are both this exact shape.
            entity.HasIndex(n => new { n.RecipientUserId, n.IsRead });
        });

        builder.Entity<Ticket>(entity =>
        {
            entity.HasKey(t => t.Id);
            entity.Property(t => t.Subject).HasMaxLength(200).IsRequired();

            entity.HasIndex(t => t.CustomerUserId);
            entity.HasIndex(t => t.AssignedAgentUserId);
            entity.HasIndex(t => t.Status);

            // Messages as an OWNED collection, not HasMany/WithOne - same
            // reason as ProductApplication.History (see its own comment):
            // a plain HasMany mis-tracks newly added rows as "Modified"
            // instead of "Added" because their Guid Id is already non-
            // default by the time EF ever sees them.
            entity.Navigation(nameof(Ticket.Messages)).UsePropertyAccessMode(PropertyAccessMode.Field);
            entity.OwnsMany(t => t.Messages, messages =>
            {
                messages.ToTable("ticket_messages");
                messages.WithOwner().HasForeignKey(m => m.TicketId);
                messages.HasKey(m => m.Id);
                messages.Property(m => m.Id).ValueGeneratedNever();
                messages.Property(m => m.Body).HasMaxLength(4000).IsRequired();
            });
        });

        builder.Entity<StaffProfile>(entity =>
        {
            entity.HasKey(s => s.Id);
            entity.Property(s => s.FullName).HasMaxLength(200).IsRequired();
            entity.HasIndex(s => s.UserId).IsUnique();
            entity.HasIndex(s => s.CreatedByAdminUserId); // SubAdmin's scoped staff/dashboard/audit queries filter on this.
        });

        builder.Entity<AuditLogEntry>(entity =>
        {
            entity.HasKey(a => a.Id);
            entity.Property(a => a.ActorEmail).HasMaxLength(256);
            entity.Property(a => a.Action).HasMaxLength(100).IsRequired();
            entity.Property(a => a.Details).HasMaxLength(1000);
            entity.Property(a => a.IpAddress).HasMaxLength(64);

            // ADM-03's viewer filters on actor and action, and always
            // sorts newest-first.
            entity.HasIndex(a => a.ActorUserId);
            entity.HasIndex(a => a.Action);
            entity.HasIndex(a => a.CreatedAtUtc);
        });

        builder.Entity<AiInsight>(entity =>
        {
            entity.HasKey(i => i.Id);
            entity.Property(i => i.ResultJson).HasColumnType("jsonb").IsRequired();
            entity.Property(i => i.InputHash).HasMaxLength(64).IsRequired();
            entity.Property(i => i.Model).HasMaxLength(100).IsRequired();

            // GetInsightsAsync's cache lookup: ticket + kind + hash of the inputs.
            entity.HasIndex(i => new { i.TicketId, i.Kind, i.InputHash });
        });

        builder.Entity<AiFeedback>(entity =>
        {
            entity.HasKey(f => f.Id);
            entity.Property(f => f.Comment).HasMaxLength(1000);
            entity.HasIndex(f => f.AiInsightId);
        });
    }
}
