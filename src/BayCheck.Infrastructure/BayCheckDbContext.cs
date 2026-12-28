using Microsoft.EntityFrameworkCore;
using BayCheck.Core.Entities;

namespace BayCheck.Infrastructure;

public sealed class BayCheckDbContext(
    DbContextOptions<BayCheckDbContext> options,
    IOrganizationContext organizationContext) : DbContext(options)
{
    public DbSet<Organization> Organizations => Set<Organization>();
    public DbSet<Store> Stores => Set<Store>();
    public DbSet<BayCheckUser> Users => Set<BayCheckUser>();
    public DbSet<StoreMembership> StoreMemberships => Set<StoreMembership>();
    public DbSet<InspectionTemplate> Templates => Set<InspectionTemplate>();
    public DbSet<TemplateVersion> TemplateVersions => Set<TemplateVersion>();
    public DbSet<TemplateItem> TemplateItems => Set<TemplateItem>();
    public DbSet<Inspection> Inspections => Set<Inspection>();
    public DbSet<InspectionAnswer> InspectionAnswers => Set<InspectionAnswer>();
    public DbSet<CorrectiveAction> CorrectiveActions => Set<CorrectiveAction>();
    public DbSet<Attachment> Attachments => Set<Attachment>();
    public DbSet<AuditEvent> AuditEvents => Set<AuditEvent>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Organization>(entity =>
        {
            entity.HasQueryFilter(item => item.Id == organizationContext.OrganizationId);
            entity.Property(item => item.Name).HasMaxLength(200);
        });

        modelBuilder.Entity<Store>(entity =>
        {
            AddOrganizationFilter(entity);
            entity.Property(item => item.Name).HasMaxLength(200);
            entity.Property(item => item.Code).HasMaxLength(50);
            entity.HasIndex(item => new { item.OrganizationId, item.Code }).IsUnique();
        });

        modelBuilder.Entity<BayCheckUser>(entity =>
        {
            AddOrganizationFilter(entity);
            entity.Property(item => item.EntraObjectId).HasMaxLength(200);
            entity.Property(item => item.DisplayName).HasMaxLength(200);
            entity.Property(item => item.Email).HasMaxLength(320);
            entity.HasIndex(item => new { item.OrganizationId, item.EntraObjectId }).IsUnique();
        });

        modelBuilder.Entity<StoreMembership>(entity =>
        {
            AddOrganizationFilter(entity);
            entity.Property(item => item.Role).HasConversion<string>().HasMaxLength(32);
            entity.HasIndex(item => new { item.StoreId, item.UserId }).IsUnique();
            entity.HasOne(item => item.User).WithMany()
                .HasForeignKey(item => item.UserId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(item => item.Store).WithMany()
                .HasForeignKey(item => item.StoreId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<InspectionTemplate>(entity =>
        {
            AddOrganizationFilter(entity);
            entity.Property(item => item.Name).HasMaxLength(200);
            entity.Property(item => item.Description).HasMaxLength(1000);
            entity.HasIndex(item => new { item.OrganizationId, item.Name }).IsUnique();
        });

        modelBuilder.Entity<TemplateVersion>(entity =>
        {
            AddOrganizationFilter(entity);
            entity.Property(item => item.Status).HasConversion<string>().HasMaxLength(32);
            entity.Property(item => item.PublishedByUserId).HasMaxLength(200);
            entity.Property(item => item.RowVersion).IsRowVersion();
            entity.HasIndex(item => new { item.TemplateId, item.Version }).IsUnique();
            entity.HasOne(item => item.Template).WithMany()
                .HasForeignKey(item => item.TemplateId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<TemplateItem>(entity =>
        {
            AddOrganizationFilter(entity);
            entity.Property(item => item.Question).HasMaxLength(500);
            entity.Property(item => item.Instructions).HasMaxLength(2000);
            entity.Property(item => item.ResponseType).HasConversion<string>().HasMaxLength(32);
            entity.Property(item => item.DefaultSeverity).HasConversion<string>().HasMaxLength(32);
            entity.HasIndex(item => new { item.TemplateVersionId, item.DisplayOrder }).IsUnique();
            entity.HasOne<TemplateVersion>().WithMany(version => version.Items)
                .HasForeignKey(item => item.TemplateVersionId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<Inspection>(entity =>
        {
            AddOrganizationFilter(entity);
            entity.Property(item => item.Status).HasConversion<string>().HasMaxLength(32);
            entity.Property(item => item.IdempotencyKey).HasMaxLength(200);
            entity.Property(item => item.RowVersion).IsRowVersion();
            entity.HasIndex(item => new { item.OrganizationId, item.IdempotencyKey })
                .IsUnique()
                .HasFilter("[IdempotencyKey] IS NOT NULL");
            entity.HasOne(item => item.Store).WithMany()
                .HasForeignKey(item => item.StoreId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(item => item.TemplateVersion).WithMany()
                .HasForeignKey(item => item.TemplateVersionId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(item => item.CreatedByUser).WithMany()
                .HasForeignKey(item => item.CreatedByUserId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<InspectionAnswer>(entity =>
        {
            AddOrganizationFilter(entity);
            entity.Property(item => item.QuestionSnapshot).HasMaxLength(500);
            entity.Property(item => item.SeveritySnapshot).HasConversion<string>().HasMaxLength(32);
            entity.Property(item => item.Note).HasMaxLength(4000);
            entity.HasIndex(item => new { item.InspectionId, item.TemplateItemId }).IsUnique();
            entity.HasOne(item => item.Inspection).WithMany(inspection => inspection.Answers)
                .HasForeignKey(item => item.InspectionId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(item => item.CorrectiveAction).WithOne(action => action.InspectionAnswer)
                .HasForeignKey<CorrectiveAction>(action => action.InspectionAnswerId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<CorrectiveAction>(entity =>
        {
            AddOrganizationFilter(entity);
            entity.Property(item => item.Status).HasConversion<string>().HasMaxLength(32);
            entity.Property(item => item.Severity).HasConversion<string>().HasMaxLength(32);
            entity.Property(item => item.FixNotes).HasMaxLength(4000);
            entity.Property(item => item.RejectionReason).HasMaxLength(4000);
            entity.Property(item => item.RowVersion).IsRowVersion();
            entity.HasIndex(item => item.InspectionAnswerId).IsUnique();
            entity.HasIndex(item => new { item.StoreId, item.Status, item.DueDate });
            entity.HasOne(item => item.Store).WithMany()
                .HasForeignKey(item => item.StoreId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.HasOne(item => item.AssignedToUser).WithMany()
                .HasForeignKey(item => item.AssignedToUserId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<Attachment>(entity =>
        {
            AddOrganizationFilter(entity);
            entity.Property(item => item.OwnerType).HasConversion<string>().HasMaxLength(64);
            entity.Property(item => item.OriginalFileName).HasMaxLength(260);
            entity.Property(item => item.ContentType).HasMaxLength(200);
            entity.Property(item => item.StorageKey).HasMaxLength(1000);
            entity.HasIndex(item => new { item.OwnerType, item.OwnerId });
        });

        modelBuilder.Entity<AuditEvent>(entity =>
        {
            AddOrganizationFilter(entity);
            entity.Property(item => item.EntityType).HasMaxLength(200);
            entity.Property(item => item.EntityId).HasMaxLength(200);
            entity.Property(item => item.Action).HasMaxLength(100);
            entity.Property(item => item.ActorUserId).HasMaxLength(200);
            entity.HasIndex(item => new { item.OrganizationId, item.EntityType, item.EntityId });
        });
    }

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        EnsureAuditEventsAreAppendOnly();
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    public override Task<int> SaveChangesAsync(
        bool acceptAllChangesOnSuccess,
        CancellationToken cancellationToken = default)
    {
        EnsureAuditEventsAreAppendOnly();
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    private void AddOrganizationFilter<TEntity>(
        Microsoft.EntityFrameworkCore.Metadata.Builders.EntityTypeBuilder<TEntity> entity)
        where TEntity : class, IOrganizationEntity =>
        entity.HasQueryFilter(item => item.OrganizationId == organizationContext.OrganizationId);

    private void EnsureAuditEventsAreAppendOnly()
    {
        var invalidAuditChange = ChangeTracker.Entries<AuditEvent>()
            .Any(entry => entry.State is EntityState.Modified or EntityState.Deleted);

        if (invalidAuditChange)
            throw new InvalidOperationException("AuditEvent records are append-only.");
    }
}

public interface IOrganizationContext
{
    Guid OrganizationId { get; }
    string? ActorUserId { get; }
    string? Email { get; }
    string DisplayName { get; }
    IReadOnlyList<string> EntraRoles { get; }
}
