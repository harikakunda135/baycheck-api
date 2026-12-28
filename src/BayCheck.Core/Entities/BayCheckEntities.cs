namespace BayCheck.Core.Entities;

public interface IOrganizationEntity
{
    Guid OrganizationId { get; set; }
}

public enum BayCheckRole
{
    Technician,
    Manager,
    Admin
}

public enum TemplateVersionStatus
{
    Draft,
    Published,
    Retired
}

public enum InspectionItemResponseType
{
    PassFail,
    PassFailNotApplicable
}

public enum InspectionStatus
{
    Draft,
    Submitted
}

public enum Severity
{
    Low,
    Medium,
    High
}

public enum CorrectiveActionStatus
{
    Open,
    Fixed,
    Verified
}

public enum AttachmentOwnerType
{
    InspectionAnswer,
    CorrectiveActionFix
}

public sealed class Organization
{
    public Guid Id { get; set; }
    public required string Name { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class Store : IOrganizationEntity
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid OrganizationId { get; set; }
    public required string Name { get; set; }
    public required string Code { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class BayCheckUser : IOrganizationEntity
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid OrganizationId { get; set; }
    public required string EntraObjectId { get; set; }
    public required string DisplayName { get; set; }
    public required string Email { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class StoreMembership : IOrganizationEntity
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid OrganizationId { get; set; }
    public Guid UserId { get; set; }
    public Guid StoreId { get; set; }
    public BayCheckRole Role { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;

    public BayCheckUser User { get; set; } = null!;
    public Store Store { get; set; } = null!;
}

public sealed class InspectionTemplate : IOrganizationEntity
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid OrganizationId { get; set; }
    public required string Name { get; set; }
    public string? Description { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class TemplateVersion : IOrganizationEntity
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid OrganizationId { get; set; }
    public Guid TemplateId { get; set; }
    public int Version { get; set; }
    public TemplateVersionStatus Status { get; set; } = TemplateVersionStatus.Draft;
    public DateTimeOffset? PublishedAt { get; set; }
    public string? PublishedByUserId { get; set; }
    public byte[] RowVersion { get; set; } = [];

    public InspectionTemplate Template { get; set; } = null!;
    public ICollection<TemplateItem> Items { get; set; } = [];
}

public sealed class TemplateItem : IOrganizationEntity
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid OrganizationId { get; set; }
    public Guid TemplateVersionId { get; set; }
    public int DisplayOrder { get; set; }
    public required string Question { get; set; }
    public string? Instructions { get; set; }
    public InspectionItemResponseType ResponseType { get; set; }
    public Severity DefaultSeverity { get; set; } = Severity.Medium;
    public bool RequiresFailureNote { get; set; } = true;
    public bool RequiresFailureEvidence { get; set; }
}

public sealed class Inspection : IOrganizationEntity
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid OrganizationId { get; set; }
    public Guid StoreId { get; set; }
    public Guid TemplateVersionId { get; set; }
    public Guid CreatedByUserId { get; set; }
    public InspectionStatus Status { get; set; } = InspectionStatus.Draft;
    public DateTimeOffset StartedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? SubmittedAt { get; set; }
    public string? IdempotencyKey { get; set; }
    public byte[] RowVersion { get; set; } = [];

    public Store Store { get; set; } = null!;
    public TemplateVersion TemplateVersion { get; set; } = null!;
    public BayCheckUser CreatedByUser { get; set; } = null!;
    public ICollection<InspectionAnswer> Answers { get; set; } = [];
}

public sealed class InspectionAnswer : IOrganizationEntity
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid OrganizationId { get; set; }
    public Guid InspectionId { get; set; }
    public Guid TemplateItemId { get; set; }
    public required string QuestionSnapshot { get; set; }
    public Severity SeveritySnapshot { get; set; }
    public int DisplayOrderSnapshot { get; set; }
    public bool? Passed { get; set; }
    public bool NotApplicable { get; set; }
    public string? Note { get; set; }

    public Inspection Inspection { get; set; } = null!;
    public CorrectiveAction? CorrectiveAction { get; set; }
}

public sealed class CorrectiveAction : IOrganizationEntity
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid OrganizationId { get; set; }
    public Guid StoreId { get; set; }
    public Guid InspectionAnswerId { get; set; }
    public Guid? AssignedToUserId { get; set; }
    public Guid? FixedByUserId { get; set; }
    public Guid? VerifiedByUserId { get; set; }
    public Severity Severity { get; set; }
    public DateOnly DueDate { get; set; }
    public CorrectiveActionStatus Status { get; set; } = CorrectiveActionStatus.Open;
    public string? FixNotes { get; set; }
    public string? RejectionReason { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? FixedAt { get; set; }
    public DateTimeOffset? VerifiedAt { get; set; }
    public byte[] RowVersion { get; set; } = [];

    public Store Store { get; set; } = null!;
    public InspectionAnswer InspectionAnswer { get; set; } = null!;
    public BayCheckUser? AssignedToUser { get; set; }
}

public sealed class Attachment : IOrganizationEntity
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid OrganizationId { get; set; }
    public Guid StoreId { get; set; }
    public AttachmentOwnerType OwnerType { get; set; }
    public Guid OwnerId { get; set; }
    public required string OriginalFileName { get; set; }
    public required string ContentType { get; set; }
    public long SizeBytes { get; set; }
    public required string StorageKey { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class AuditEvent : IOrganizationEntity
{
    public long Id { get; set; }
    public Guid OrganizationId { get; set; }
    public Guid? StoreId { get; set; }
    public required string EntityType { get; set; }
    public required string EntityId { get; set; }
    public required string Action { get; set; }
    public required string ActorUserId { get; set; }
    public string? SummaryJson { get; set; }
    public DateTimeOffset OccurredAt { get; set; } = DateTimeOffset.UtcNow;
}
