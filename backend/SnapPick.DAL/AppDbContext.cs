using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using SnapPick.Common.Entities;
using SnapPick.Common.Interfaces;

namespace SnapPick.DAL;

// Unit of work + repositories (EF Core). Also stamps audit fields and writes the audit trail.
public class AppDbContext(DbContextOptions<AppDbContext> options, ICurrentUser currentUser) : DbContext(options)
{
    public DbSet<Admin> Admins => Set<Admin>();
    public DbSet<Client> Clients => Set<Client>();
    public DbSet<Agent> Agents => Set<Agent>();
    public DbSet<SortingCenter> SortingCenters => Set<SortingCenter>();
    public DbSet<Driver> Drivers => Set<Driver>();
    public DbSet<ParcelSize> ParcelSizes => Set<ParcelSize>();
    public DbSet<PricingRule> PricingRules => Set<PricingRule>();
    public DbSet<Parcel> Parcels => Set<Parcel>();
    public DbSet<ParcelStatusHistory> ParcelStatusHistory => Set<ParcelStatusHistory>();
    public DbSet<ParcelCode> ParcelCodes => Set<ParcelCode>();
    public DbSet<Transfer> Transfers => Set<Transfer>();
    public DbSet<ProofOfDelivery> ProofOfDelivery => Set<ProofOfDelivery>();
    public DbSet<ReturnRequest> ReturnRequests => Set<ReturnRequest>();
    public DbSet<ParcelException> ParcelExceptions => Set<ParcelException>();
    public DbSet<Payment> Payments => Set<Payment>();
    public DbSet<Notification> Notifications => Set<Notification>();
    public DbSet<SystemSetting> SystemSettings => Set<SystemSetting>();
    public DbSet<EmailMessage> EmailMessages => Set<EmailMessage>();
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();

    // Tables whose changes are audited no matter who makes them (document: "Audit logs should track").
    private static readonly HashSet<Type> AlwaysAudited =
    [
        typeof(Parcel), typeof(Transfer), typeof(ProofOfDelivery), typeof(ParcelException),
        typeof(ReturnRequest), typeof(PricingRule), typeof(ParcelSize), typeof(Agent), typeof(SystemSetting)
    ];

    // Never written to the audit log.
    private static readonly HashSet<string> SecretProperties = [nameof(IAccount.PasswordHash), nameof(ParcelCode.PickupPin), nameof(SnapPick.Common.Entities.ProofOfDelivery.PickupCode)];

    protected override void OnModelCreating(ModelBuilder b)
    {
        b.Entity<Admin>().HasKey(x => x.AdminId);
        b.Entity<Admin>().HasIndex(x => x.Email).IsUnique();
        b.Entity<Client>().HasKey(x => x.ClientId);
        b.Entity<Client>().HasIndex(x => x.Email).IsUnique();
        b.Entity<Agent>().HasKey(x => x.AgentId);
        b.Entity<Agent>().HasIndex(x => x.Email).IsUnique();
        b.Entity<SortingCenter>().HasKey(x => x.SortingCenterId);
        b.Entity<SortingCenter>().HasIndex(x => x.Email).IsUnique();
        b.Entity<Driver>().HasKey(x => x.DriverId);
        b.Entity<Driver>().HasIndex(x => x.Email).IsUnique();
        b.Entity<Driver>().HasIndex(x => x.LicenseNumber).IsUnique();
        b.Entity<ParcelSize>().HasKey(x => x.ParcelSizeId);
        b.Entity<ParcelSize>().HasIndex(x => x.Code).IsUnique();
        b.Entity<PricingRule>().HasKey(x => x.PricingRuleId);
        b.Entity<PricingRule>().HasIndex(x => x.Code).IsUnique();

        b.Entity<Parcel>(e =>
        {
            e.HasKey(x => x.ParcelId);
            e.HasIndex(x => x.TrackingNumber).IsUnique();
            e.HasIndex(x => x.Status);
            e.HasIndex(x => x.RecipientEmail);
            e.HasOne(x => x.Sender).WithMany().HasForeignKey(x => x.SenderId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Recipient).WithMany().HasForeignKey(x => x.RecipientId).OnDelete(DeleteBehavior.SetNull);
            e.HasOne(x => x.DropoffAgent).WithMany().HasForeignKey(x => x.DropoffAgentId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.PickupAgent).WithMany().HasForeignKey(x => x.PickupAgentId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.ParcelSize).WithMany().HasForeignKey(x => x.ParcelSizeId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Service).WithMany().HasForeignKey(x => x.PricingRuleId).OnDelete(DeleteBehavior.Restrict);
            e.HasMany(x => x.History).WithOne().HasForeignKey(x => x.ParcelId);
            e.HasMany(x => x.Codes).WithOne().HasForeignKey(x => x.ParcelId);
        });

        b.Entity<ParcelStatusHistory>().HasKey(x => x.HistoryId);
        b.Entity<ParcelCode>(e =>
        {
            e.HasKey(x => x.CodeId);
            e.HasIndex(x => x.QrCode).IsUnique();
            // Business rule: pickup codes must be unique among parcels still waiting to be collected.
            e.HasIndex(x => x.PickupPin).IsUnique().HasFilter("is_used = false");
        });
        b.Entity<Transfer>(e =>
        {
            e.HasKey(x => x.TransferId);
            e.HasOne(x => x.SortingCenter).WithMany().HasForeignKey(x => x.SortingCenterId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.ToSortingCenter).WithMany().HasForeignKey(x => x.ToSortingCenterId).OnDelete(DeleteBehavior.Restrict);
        });
        b.Entity<ProofOfDelivery>(e =>
        {
            e.HasKey(x => x.PodId);
            e.HasOne<Parcel>().WithMany().HasForeignKey(x => x.ParcelId);
            e.HasOne<Driver>().WithMany().HasForeignKey(x => x.DriverId);
            e.HasOne<Agent>().WithMany().HasForeignKey(x => x.AgentId);
        });
        b.Entity<ReturnRequest>().HasKey(x => x.ReturnId);
        b.Entity<ParcelException>(e =>
        {
            e.HasKey(x => x.ExceptionId);
            e.HasIndex(x => x.Status);
        });
        b.Entity<Payment>().HasKey(x => x.PaymentId);
        b.Entity<Payment>().HasOne<Client>().WithMany().HasForeignKey(x => x.ClientId);
        b.Entity<Notification>(e =>
        {
            e.HasKey(x => x.NotificationId);
            e.HasOne<Client>().WithMany().HasForeignKey(x => x.ClientId);
            e.HasOne<Parcel>().WithMany().HasForeignKey(x => x.ParcelId);
        });
        b.Entity<SystemSetting>().HasKey(x => x.Key);
        b.Entity<EmailMessage>(e =>
        {
            e.HasKey(x => x.EmailMessageId);
            e.HasIndex(x => new { x.Status, x.NextAttemptAt });
            e.HasOne<Parcel>().WithMany().HasForeignKey(x => x.ParcelId).OnDelete(DeleteBehavior.SetNull);
        });
        b.Entity<AuditLog>(e =>
        {
            e.HasKey(x => x.LogId);
            e.HasIndex(x => new { x.TableName, x.CreatedAt });
            e.Property(x => x.OldValues).HasColumnType("jsonb");
            e.Property(x => x.NewValues).HasColumnType("jsonb");
        });

        // Store enums as readable strings instead of numbers.
        foreach (var entity in b.Model.GetEntityTypes())
            foreach (var prop in entity.GetProperties().Where(p => p.ClrType.IsEnum || Nullable.GetUnderlyingType(p.ClrType)?.IsEnum == true))
                prop.SetProviderClrType(typeof(string));
    }

    private string? Actor => currentUser.Role is null || currentUser.Id is null ? null : $"{currentUser.Role}#{currentUser.Id}";
    private bool IsStaff => currentUser.Role is Roles.Admin or Roles.OperationsManager;

    public override async Task<int> SaveChangesAsync(CancellationToken ct = default)
    {
        var now = DateTime.UtcNow;
        var actor = Actor;

        foreach (var entry in ChangeTracker.Entries<AuditableEntity>())
        {
            if (entry.State == EntityState.Added)
            {
                entry.Entity.CreatedAt = now;
                entry.Entity.CreatedBy ??= actor;
            }
            if (entry.State is EntityState.Added or EntityState.Modified)
            {
                entry.Entity.UpdatedAt = now;
                entry.Entity.UpdatedBy = actor ?? entry.Entity.UpdatedBy;
            }
        }
        foreach (var entry in ChangeTracker.Entries<ParcelStatusHistory>().Where(e => e.State == EntityState.Added))
        {
            entry.Entity.CreatedAt = now;
            entry.Entity.ChangedBy ??= actor;
        }

        // Added rows only get their id after saving, so the audit entries are written in a second pass.
        var staff = IsStaff;
        var pending = ChangeTracker.Entries()
            .Where(e => e.Entity is not AuditLog && e.State is EntityState.Added or EntityState.Modified or EntityState.Deleted)
            .Where(e => staff || AlwaysAudited.Contains(e.Metadata.ClrType))
            .Select(e => new PendingAudit(e, e.State, e.State == EntityState.Added ? null : Snapshot(e, original: true)))
            .ToList();

        var result = await base.SaveChangesAsync(ct);
        if (pending.Count == 0) return result;

        foreach (var p in pending)
        {
            var newValues = p.State == EntityState.Deleted ? null : Snapshot(p.Entry, original: false);
            if (p.State == EntityState.Modified && newValues == p.OldValues) continue;
            AuditLogs.Add(new AuditLog
            {
                AdminId = currentUser.Role == Roles.Admin || currentUser.Role == Roles.OperationsManager ? currentUser.Id : null,
                ActorRole = currentUser.Role ?? "System",
                ActorId = currentUser.Id,
                ActorName = currentUser.Name ?? "Background job",
                TableName = p.Entry.Metadata.GetTableName() ?? p.Entry.Metadata.ClrType.Name,
                RecordId = string.Join("/", p.Entry.Properties.Where(x => x.Metadata.IsPrimaryKey()).Select(x => x.CurrentValue?.ToString())),
                Action = p.State switch
                {
                    EntityState.Added => AuditAction.Create,
                    EntityState.Deleted => AuditAction.Delete,
                    _ => AuditAction.Update
                },
                OldValues = p.OldValues,
                NewValues = newValues,
                CreatedAt = now
            });
        }
        await base.SaveChangesAsync(ct);
        return result;
    }

    private record PendingAudit(EntityEntry Entry, EntityState State, string? OldValues);

    private static string Snapshot(EntityEntry entry, bool original) =>
        JsonSerializer.Serialize(entry.Properties
            .Where(p => !SecretProperties.Contains(p.Metadata.Name))
            .Where(p => p.Metadata.Name is not (nameof(AuditableEntity.UpdatedAt) or nameof(AuditableEntity.UpdatedBy)))
            .ToDictionary(p => p.Metadata.Name, p => original ? p.OriginalValue : p.CurrentValue));
}
