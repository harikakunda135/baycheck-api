using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using BayCheck.Api.Authentication;
using BayCheck.Core;
using BayCheck.Core.Entities;
using BayCheck.Infrastructure;

namespace BayCheck.Api.Controllers;

[ApiController]
[Route("api/actions")]
public sealed class CorrectiveActionsController(
    BayCheckDbContext db,
    IOrganizationContext currentUser,
    IStoreAccessService storeAccess) : ControllerBase
{
    [HttpGet]
    [Authorize(Policy = BayCheckAuthorization.Access)]
    public async Task<ActionResult<IReadOnlyList<CorrectiveActionResponse>>> Get(
        [FromQuery] Guid? storeId,
        [FromQuery] CorrectiveActionStatus? status,
        [FromQuery] Severity? severity,
        [FromQuery] bool overdue,
        CancellationToken cancellationToken)
    {
        var memberships = await storeAccess.GetMembershipsAsync(cancellationToken);
        var allowedStoreIds = memberships.Select(item => item.StoreId).ToArray();
        if (storeId.HasValue && !allowedStoreIds.Contains(storeId.Value))
            return Forbid();

        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        var query = ActionQuery()
            .Where(action =>
                allowedStoreIds.Contains(action.StoreId)
                && (!storeId.HasValue || action.StoreId == storeId.Value));
        if (status.HasValue)
            query = query.Where(action => action.Status == status.Value);
        if (severity.HasValue)
            query = query.Where(action => action.Severity == severity.Value);
        if (overdue)
            query = query.Where(action =>
                action.Status != CorrectiveActionStatus.Verified && action.DueDate < today);

        var actions = await query
            .OrderByDescending(action => action.Severity)
            .ThenBy(action => action.DueDate)
            .ToListAsync(cancellationToken);
        return Ok(actions.Select(ToResponse).ToArray());
    }

    [HttpGet("{id:guid}")]
    [Authorize(Policy = BayCheckAuthorization.Access)]
    public async Task<ActionResult<CorrectiveActionResponse>> GetById(
        Guid id,
        CancellationToken cancellationToken)
    {
        var action = await LoadActionAsync(id, cancellationToken);
        if (action is null)
            return NotFound();
        if (!await storeAccess.CanAccessStoreAsync(
                action.StoreId,
                BayCheckRole.Technician,
                cancellationToken))
        {
            return NotFound();
        }

        return Ok(ToResponse(action));
    }

    [HttpPatch("{id:guid}/assignment")]
    [Authorize(Policy = BayCheckAuthorization.Manager)]
    public async Task<ActionResult<CorrectiveActionResponse>> Assign(
        Guid id,
        AssignActionRequest request,
        CancellationToken cancellationToken)
    {
        var action = await LoadActionAsync(id, cancellationToken);
        if (action is null)
            return NotFound();
        if (!await storeAccess.CanAccessStoreAsync(
                action.StoreId,
                BayCheckRole.Manager,
                cancellationToken))
        {
            return Forbid();
        }
        if (action.Status == CorrectiveActionStatus.Verified)
        {
            return Conflict(new ProblemDetails
            {
                Title = "Action is verified",
                Detail = "Verified actions cannot be reassigned."
            });
        }
        if (!Enum.IsDefined(request.Severity))
        {
            return ValidationProblem(new ValidationProblemDetails(new Dictionary<string, string[]>
            {
                ["severity"] = ["A valid severity is required."]
            }));
        }

        BayCheckUser? owner = null;
        if (request.OwnerUserId.HasValue)
        {
            owner = await db.Users.FirstOrDefaultAsync(
                user =>
                    user.Id == request.OwnerUserId.Value
                    && user.IsActive
                    && db.StoreMemberships.Any(membership =>
                        membership.UserId == user.Id
                        && membership.StoreId == action.StoreId
                        && membership.IsActive),
                cancellationToken);
            if (owner is null)
            {
                return ValidationProblem(new ValidationProblemDetails(new Dictionary<string, string[]>
                {
                    ["ownerUserId"] = ["The owner must be an active member of the action's store."]
                }));
            }
        }

        var previousOwner = action.AssignedToUserId;
        action.AssignedToUserId = owner?.Id;
        action.AssignedToUser = owner;
        action.DueDate = request.DueDate;
        action.Severity = request.Severity;
        action.UpdatedAt = DateTimeOffset.UtcNow;
        db.AuditEvents.Add(CreateAudit(
            action,
            "Assigned",
            new
            {
                PreviousOwnerUserId = previousOwner,
                OwnerUserId = action.AssignedToUserId,
                action.DueDate,
                action.Severity
            }));
        await db.SaveChangesAsync(cancellationToken);
        return Ok(ToResponse(action));
    }

    [HttpPost("{id:guid}/fix")]
    [Authorize(Policy = BayCheckAuthorization.Access)]
    public async Task<ActionResult<CorrectiveActionResponse>> Fix(
        Guid id,
        FixActionRequest request,
        CancellationToken cancellationToken)
    {
        var action = await LoadActionAsync(id, cancellationToken);
        if (action is null)
            return NotFound();
        if (!await storeAccess.CanAccessStoreAsync(
                action.StoreId,
                BayCheckRole.Technician,
                cancellationToken))
        {
            return Forbid();
        }

        var user = await storeAccess.GetCurrentUserAsync(cancellationToken);
        if (user is null || action.AssignedToUserId != user.Id)
            return Forbid();
        CorrectiveActionStateMachine.EnsureValidTransition(
            action.Status,
            CorrectiveActionStatus.Fixed);
        if (string.IsNullOrWhiteSpace(request.Notes))
        {
            return ValidationProblem(new ValidationProblemDetails(new Dictionary<string, string[]>
            {
                ["notes"] = ["Fix notes are required."]
            }));
        }
        if (!SetRowVersion(request.RowVersion, action))
            return InvalidRowVersion();

        action.Status = CorrectiveActionStatus.Fixed;
        action.FixedByUserId = user.Id;
        action.FixedAt = DateTimeOffset.UtcNow;
        action.FixNotes = request.Notes.Trim();
        action.RejectionReason = null;
        action.UpdatedAt = action.FixedAt.Value;
        db.AuditEvents.Add(CreateAudit(action, "Fixed", new { action.FixNotes }));
        await db.SaveChangesAsync(cancellationToken);
        return Ok(ToResponse(action));
    }

    [HttpPost("{id:guid}/verify")]
    [Authorize(Policy = BayCheckAuthorization.Manager)]
    public async Task<ActionResult<CorrectiveActionResponse>> Verify(
        Guid id,
        VerifyActionRequest request,
        CancellationToken cancellationToken)
    {
        var action = await LoadActionAsync(id, cancellationToken);
        if (action is null)
            return NotFound();
        if (!await storeAccess.CanAccessStoreAsync(
                action.StoreId,
                BayCheckRole.Manager,
                cancellationToken))
        {
            return Forbid();
        }

        var verifier = await storeAccess.GetCurrentUserAsync(cancellationToken);
        if (verifier is null || action.FixedByUserId == verifier.Id)
            return Forbid();
        CorrectiveActionStateMachine.EnsureValidTransition(
            action.Status,
            CorrectiveActionStatus.Verified);
        if (!SetRowVersion(request.RowVersion, action))
            return InvalidRowVersion();

        action.Status = CorrectiveActionStatus.Verified;
        action.VerifiedByUserId = verifier.Id;
        action.VerifiedAt = DateTimeOffset.UtcNow;
        action.UpdatedAt = action.VerifiedAt.Value;
        db.AuditEvents.Add(CreateAudit(
            action,
            "Verified",
            new { action.VerifiedByUserId, action.VerifiedAt }));
        await db.SaveChangesAsync(cancellationToken);
        return Ok(ToResponse(action));
    }

    [HttpPost("{id:guid}/reject")]
    [Authorize(Policy = BayCheckAuthorization.Manager)]
    public async Task<ActionResult<CorrectiveActionResponse>> Reject(
        Guid id,
        RejectActionRequest request,
        CancellationToken cancellationToken)
    {
        var action = await LoadActionAsync(id, cancellationToken);
        if (action is null)
            return NotFound();
        if (!await storeAccess.CanAccessStoreAsync(
                action.StoreId,
                BayCheckRole.Manager,
                cancellationToken))
        {
            return Forbid();
        }

        var reviewer = await storeAccess.GetCurrentUserAsync(cancellationToken);
        if (reviewer is null || action.FixedByUserId == reviewer.Id)
            return Forbid();
        CorrectiveActionStateMachine.EnsureValidTransition(
            action.Status,
            CorrectiveActionStatus.Open);
        if (string.IsNullOrWhiteSpace(request.Reason))
        {
            return ValidationProblem(new ValidationProblemDetails(new Dictionary<string, string[]>
            {
                ["reason"] = ["A rejection reason is required."]
            }));
        }
        if (!SetRowVersion(request.RowVersion, action))
            return InvalidRowVersion();

        var previousFixer = action.FixedByUserId;
        action.Status = CorrectiveActionStatus.Open;
        action.RejectionReason = request.Reason.Trim();
        action.FixedByUserId = null;
        action.FixedAt = null;
        action.UpdatedAt = DateTimeOffset.UtcNow;
        db.AuditEvents.Add(CreateAudit(
            action,
            "FixRejected",
            new { PreviousFixerUserId = previousFixer, action.RejectionReason }));
        await db.SaveChangesAsync(cancellationToken);
        return Ok(ToResponse(action));
    }

    [HttpGet("{id:guid}/audit")]
    [Authorize(Policy = BayCheckAuthorization.Access)]
    public async Task<ActionResult<IReadOnlyList<AuditEventResponse>>> GetAudit(
        Guid id,
        CancellationToken cancellationToken)
    {
        var action = await db.CorrectiveActions
            .AsNoTracking()
            .FirstOrDefaultAsync(item => item.Id == id, cancellationToken);
        if (action is null)
            return NotFound();
        if (!await storeAccess.CanAccessStoreAsync(
                action.StoreId,
                BayCheckRole.Technician,
                cancellationToken))
        {
            return NotFound();
        }

        var audit = await db.AuditEvents
            .AsNoTracking()
            .Where(item =>
                item.EntityType == nameof(CorrectiveAction)
                && item.EntityId == id.ToString())
            .OrderByDescending(item => item.OccurredAt)
            .Select(item => new AuditEventResponse(
                item.Id,
                item.StoreId,
                item.EntityType,
                item.EntityId,
                item.Action,
                item.ActorUserId,
                item.SummaryJson,
                item.OccurredAt))
            .ToListAsync(cancellationToken);
        return Ok(audit);
    }

    private IQueryable<CorrectiveAction> ActionQuery() =>
        db.CorrectiveActions
            .Include(action => action.InspectionAnswer)
                .ThenInclude(answer => answer.Inspection)
            .Include(action => action.AssignedToUser);

    private Task<CorrectiveAction?> LoadActionAsync(
        Guid id,
        CancellationToken cancellationToken) =>
        ActionQuery().FirstOrDefaultAsync(action => action.Id == id, cancellationToken);

    private AuditEvent CreateAudit(
        CorrectiveAction action,
        string eventAction,
        object summary) => new()
        {
            OrganizationId = currentUser.OrganizationId,
            StoreId = action.StoreId,
            EntityType = nameof(CorrectiveAction),
            EntityId = action.Id.ToString(),
            Action = eventAction,
            ActorUserId = currentUser.ActorUserId!,
            SummaryJson = JsonSerializer.Serialize(summary)
        };

    private static CorrectiveActionResponse ToResponse(CorrectiveAction action) => new(
        action.Id,
        action.StoreId,
        action.InspectionAnswer.InspectionId,
        action.InspectionAnswerId,
        action.InspectionAnswer.QuestionSnapshot,
        action.InspectionAnswer.Note,
        action.Status,
        action.Severity,
        action.DueDate,
        action.AssignedToUserId,
        action.AssignedToUser?.DisplayName,
        action.FixedByUserId,
        action.FixNotes,
        action.VerifiedByUserId,
        action.RejectionReason,
        action.CreatedAt,
        action.UpdatedAt,
        action.FixedAt,
        action.VerifiedAt,
        Convert.ToBase64String(action.RowVersion));

    private bool SetRowVersion(string rowVersion, CorrectiveAction action)
    {
        try
        {
            var bytes = Convert.FromBase64String(rowVersion);
            if (bytes.Length == 0)
                return false;
            db.Entry(action).Property(item => item.RowVersion).OriginalValue = bytes;
            return true;
        }
        catch (FormatException)
        {
            return false;
        }
    }

    private ActionResult InvalidRowVersion() =>
        ValidationProblem(new ValidationProblemDetails(new Dictionary<string, string[]>
        {
            ["rowVersion"] = ["RowVersion must be a valid concurrency token."]
        }));
}
