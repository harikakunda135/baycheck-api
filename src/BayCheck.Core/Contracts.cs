using BayCheck.Core.Entities;

namespace BayCheck.Core;

public sealed record CurrentUserResponse(
    Guid Id,
    string DisplayName,
    string Email,
    IReadOnlyList<string> EntraRoles,
    IReadOnlyList<StoreResponse> Stores);

public sealed record StoreResponse(
    Guid Id,
    string Name,
    string Code,
    BayCheckRole Role);

public sealed record StoreMemberResponse(Guid Id, string DisplayName, BayCheckRole Role);

public sealed record CreateStoreRequest(string Name, string Code);

public sealed record StoreMembershipRequest(
    string EntraObjectId,
    string DisplayName,
    string Email,
    BayCheckRole Role,
    bool IsActive);

public sealed record TemplateItemRequest(
    int DisplayOrder,
    string Question,
    string? Instructions,
    InspectionItemResponseType ResponseType,
    Severity DefaultSeverity,
    bool RequiresFailureNote,
    bool RequiresFailureEvidence);

public sealed record CreateTemplateRequest(
    string Name,
    string? Description,
    IReadOnlyList<TemplateItemRequest> Items);

public sealed record CreateTemplateVersionRequest(IReadOnlyList<TemplateItemRequest> Items);

public sealed record UpdateTemplateVersionRequest(
    IReadOnlyList<TemplateItemRequest> Items,
    string RowVersion,
    string? Name = null,
    string? Description = null);

public sealed record TemplateResponse(
    Guid Id,
    string Name,
    string? Description,
    bool IsActive,
    IReadOnlyList<TemplateVersionResponse> Versions);

public sealed record TemplateVersionResponse(
    Guid Id,
    int Version,
    TemplateVersionStatus Status,
    DateTimeOffset? PublishedAt,
    IReadOnlyList<TemplateItemResponse> Items,
    string RowVersion);

public sealed record TemplateItemResponse(
    Guid Id,
    int DisplayOrder,
    string Question,
    string? Instructions,
    InspectionItemResponseType ResponseType,
    Severity DefaultSeverity,
    bool RequiresFailureNote,
    bool RequiresFailureEvidence);

public sealed record PublishTemplateVersionRequest(string RowVersion);

public sealed record CreateInspectionRequest(Guid StoreId, Guid TemplateVersionId);

public sealed record InspectionAnswerRequest(
    Guid TemplateItemId,
    bool? Passed,
    bool NotApplicable,
    string? Note);

public sealed record SaveInspectionAnswersRequest(IReadOnlyList<InspectionAnswerRequest> Answers, string RowVersion);

public sealed record SubmitInspectionRequest(string RowVersion);

public sealed record InspectionResponse(
    Guid Id,
    Guid StoreId,
    Guid TemplateVersionId,
    string CreatedByDisplayName,
    InspectionStatus Status,
    DateTimeOffset StartedAt,
    DateTimeOffset? SubmittedAt,
    IReadOnlyList<InspectionAnswerResponse> Answers,
    string RowVersion);

public sealed record InspectionAnswerResponse(
    Guid Id,
    Guid TemplateItemId,
    string Question,
    InspectionItemResponseType ResponseType,
    bool RequiresFailureNote,
    Severity Severity,
    int DisplayOrder,
    bool? Passed,
    bool NotApplicable,
    string? Note,
    Guid? CorrectiveActionId);

public sealed record AssignActionRequest(Guid? OwnerUserId, DateOnly DueDate, Severity Severity);

public sealed record FixActionRequest(string Notes, string RowVersion);

public sealed record VerifyActionRequest(string RowVersion);

public sealed record RejectActionRequest(string Reason, string RowVersion);

public sealed record CorrectiveActionResponse(
    Guid Id,
    Guid StoreId,
    Guid InspectionId,
    Guid InspectionAnswerId,
    string Question,
    string? FailureNote,
    CorrectiveActionStatus Status,
    Severity Severity,
    DateOnly DueDate,
    Guid? AssignedToUserId,
    string? AssignedToDisplayName,
    Guid? FixedByUserId,
    string? FixNotes,
    Guid? VerifiedByUserId,
    string? RejectionReason,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt,
    DateTimeOffset? FixedAt,
    DateTimeOffset? VerifiedAt,
    string RowVersion);

public sealed record AuditEventResponse(
    long Id,
    Guid? StoreId,
    string EntityType,
    string EntityId,
    string Action,
    string ActorUserId,
    string? SummaryJson,
    DateTimeOffset OccurredAt);

public sealed record DashboardSummaryResponse(
    int OpenActions,
    int HighSeverityActions,
    int OverdueActions,
    int SubmittedInspections);

public sealed record DashboardActionResponse(
    Guid Id,
    string Question,
    Severity Severity,
    DateOnly DueDate,
    CorrectiveActionStatus Status,
    string? AssignedToDisplayName);

public sealed class InvalidWorkflowTransitionException(
    CorrectiveActionStatus current,
    CorrectiveActionStatus target)
    : Exception($"Cannot transition corrective action from '{current}' to '{target}'.")
{
    public CorrectiveActionStatus Current { get; } = current;
    public CorrectiveActionStatus Target { get; } = target;
}

public static class CorrectiveActionStateMachine
{
    public static bool CanTransition(
        CorrectiveActionStatus current,
        CorrectiveActionStatus target) =>
        (current, target) is
            (CorrectiveActionStatus.Open, CorrectiveActionStatus.Fixed) or
            (CorrectiveActionStatus.Fixed, CorrectiveActionStatus.Verified) or
            (CorrectiveActionStatus.Fixed, CorrectiveActionStatus.Open);

    public static void EnsureValidTransition(
        CorrectiveActionStatus current,
        CorrectiveActionStatus target)
    {
        if (!CanTransition(current, target))
            throw new InvalidWorkflowTransitionException(current, target);
    }
}
