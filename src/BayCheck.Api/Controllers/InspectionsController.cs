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
[Route("api/inspections")]
public sealed class InspectionsController(
    BayCheckDbContext db,
    IOrganizationContext currentUser,
    IStoreAccessService storeAccess) : ControllerBase
{
    [HttpGet]
    [Authorize(Policy = BayCheckAuthorization.Access)]
    public async Task<ActionResult<IReadOnlyList<InspectionResponse>>> Get(
        [FromQuery] Guid? storeId,
        [FromQuery] InspectionStatus? status,
        CancellationToken cancellationToken)
    {
        var memberships = await storeAccess.GetMembershipsAsync(cancellationToken);
        var allowedStoreIds = memberships.Select(item => item.StoreId).ToArray();
        if (storeId.HasValue && !allowedStoreIds.Contains(storeId.Value))
            return Forbid();

        var query = db.Inspections
            .AsNoTracking()
            .Include(inspection => inspection.CreatedByUser)
            .Include(inspection => inspection.TemplateVersion)
                .ThenInclude(version => version.Items)
            .Include(inspection => inspection.Answers)
                .ThenInclude(answer => answer.CorrectiveAction)
            .Where(inspection =>
                allowedStoreIds.Contains(inspection.StoreId)
                && (!storeId.HasValue || inspection.StoreId == storeId));
        if (status.HasValue)
            query = query.Where(inspection => inspection.Status == status.Value);

        var inspections = await query
            .OrderByDescending(inspection => inspection.StartedAt)
            .ToListAsync(cancellationToken);

        return Ok(inspections.Select(ToResponse).ToArray());
    }

    [HttpGet("{id:guid}")]
    [Authorize(Policy = BayCheckAuthorization.Access)]
    public async Task<ActionResult<InspectionResponse>> GetById(
        Guid id,
        CancellationToken cancellationToken)
    {
        var inspection = await LoadInspectionAsync(id, cancellationToken);
        if (inspection is null)
            return NotFound();
        if (!await storeAccess.CanAccessStoreAsync(
                inspection.StoreId,
                BayCheckRole.Technician,
                cancellationToken))
        {
            return NotFound();
        }

        return Ok(ToResponse(inspection));
    }

    [HttpPost]
    [Authorize(Policy = BayCheckAuthorization.Access)]
    public async Task<ActionResult<InspectionResponse>> Create(
        CreateInspectionRequest request,
        CancellationToken cancellationToken)
    {
        if (!await storeAccess.CanAccessStoreAsync(
                request.StoreId,
                BayCheckRole.Technician,
                cancellationToken))
        {
            return Forbid();
        }

        var user = await storeAccess.GetCurrentUserAsync(cancellationToken);
        if (user is null)
            return Forbid();

        var idempotencyKey = Request.Headers["Idempotency-Key"].FirstOrDefault()?.Trim();
        if (idempotencyKey?.Length > 200)
        {
            return ValidationProblem(new ValidationProblemDetails(new Dictionary<string, string[]>
            {
                ["idempotencyKey"] = ["Idempotency keys cannot exceed 200 characters."]
            }));
        }
        if (!string.IsNullOrWhiteSpace(idempotencyKey))
        {
            var existing = await LoadInspectionByKeyAsync(idempotencyKey, cancellationToken);
            if (existing is not null)
            {
                if (existing.CreatedByUserId != user.Id
                    || existing.StoreId != request.StoreId
                    || existing.TemplateVersionId != request.TemplateVersionId)
                {
                    return Conflict(new ProblemDetails
                    {
                        Title = "Idempotency key already used",
                        Detail = "Use a new idempotency key for a different inspection request."
                    });
                }

                return Ok(ToResponse(existing));
            }
        }

        var version = await db.TemplateVersions
            .Include(item => item.Items)
            .FirstOrDefaultAsync(
                item =>
                    item.Id == request.TemplateVersionId
                    && item.Status == TemplateVersionStatus.Published,
                cancellationToken);
        if (version is null)
            return Conflict(new ProblemDetails
            {
                Title = "Template version unavailable",
                Detail = "The selected checklist must be a published version."
            });
        if (version.Items.Any(item => item.RequiresFailureEvidence))
            return EvidenceNotSupported();

        var inspection = new Inspection
        {
            OrganizationId = currentUser.OrganizationId,
            StoreId = request.StoreId,
            TemplateVersionId = version.Id,
            TemplateVersion = version,
            CreatedByUserId = user.Id,
            IdempotencyKey = string.IsNullOrWhiteSpace(idempotencyKey) ? null : idempotencyKey,
            Answers = version.Items
                .OrderBy(item => item.DisplayOrder)
                .Select(item => new InspectionAnswer
                {
                    OrganizationId = currentUser.OrganizationId,
                    TemplateItemId = item.Id,
                    QuestionSnapshot = item.Question,
                    SeveritySnapshot = item.DefaultSeverity,
                    DisplayOrderSnapshot = item.DisplayOrder
                })
                .ToList(),
            CreatedByUser = user
        };
        // The current user was loaded without tracking and already exists.
        db.Attach(user);
        db.Inspections.Add(inspection);
        db.AuditEvents.Add(CreateAudit(
            inspection,
            "Created",
            currentUser.ActorUserId!,
            new { inspection.StoreId, inspection.TemplateVersionId }));

        await db.SaveChangesAsync(cancellationToken);
        return CreatedAtAction(nameof(GetById), new { id = inspection.Id }, ToResponse(inspection));
    }

    [HttpPut("{id:guid}/answers")]
    [Authorize(Policy = BayCheckAuthorization.Access)]
    public async Task<ActionResult<InspectionResponse>> SaveAnswers(
        Guid id,
        SaveInspectionAnswersRequest request,
        CancellationToken cancellationToken)
    {
        var inspection = await LoadInspectionAsync(id, cancellationToken);
        if (inspection is null)
            return NotFound();
        if (!await CanEditOwnInspectionAsync(inspection, cancellationToken))
            return Forbid();
        if (inspection.Status != InspectionStatus.Draft)
        {
            return Conflict(new ProblemDetails
            {
                Title = "Inspection is submitted",
                Detail = "Answers cannot be changed after an inspection is submitted."
            });
        }

        if (!SetRowVersion(request.RowVersion, inspection))
        {
            return ValidationProblem(new ValidationProblemDetails(new Dictionary<string, string[]>
            {
                ["rowVersion"] = ["RowVersion must be a valid concurrency token."]
            }));
        }
        if (!db.Entry(inspection).Property(item => item.RowVersion).OriginalValue.SequenceEqual(inspection.RowVersion))
        {
            return Conflict(new ProblemDetails
            {
                Title = "Inspection changed",
                Detail = "Reload the inspection before saving answers."
            });
        }

        var duplicateItem = request.Answers
            .GroupBy(answer => answer.TemplateItemId)
            .FirstOrDefault(group => group.Count() > 1);
        if (duplicateItem is not null)
        {
            return ValidationProblem(new ValidationProblemDetails(new Dictionary<string, string[]>
            {
                ["answers"] = ["Each checklist item can be supplied at most once."]
            }));
        }

        var validItemIds = inspection.Answers.Select(answer => answer.TemplateItemId).ToHashSet();
        if (request.Answers.Any(answer => !validItemIds.Contains(answer.TemplateItemId)))
        {
            return ValidationProblem(new ValidationProblemDetails(new Dictionary<string, string[]>
            {
                ["answers"] = ["One or more answers do not belong to this inspection's template."]
            }));
        }

        if (request.Answers.Any(answer =>
                answer.NotApplicable
                && GetResponseType(inspection, answer.TemplateItemId) != InspectionItemResponseType.PassFailNotApplicable))
        {
            return ValidationProblem(new ValidationProblemDetails(new Dictionary<string, string[]>
            {
                ["answers"] = ["Not applicable is not allowed for one or more checklist items."]
            }));
        }

        foreach (var answerRequest in request.Answers)
        {
            var answer = inspection.Answers.Single(item =>
                item.TemplateItemId == answerRequest.TemplateItemId);
            if (answerRequest.Passed.HasValue && answerRequest.NotApplicable)
            {
                return ValidationProblem(new ValidationProblemDetails(new Dictionary<string, string[]>
                {
                    ["answers"] = ["An answer cannot be both passed/failed and not applicable."]
                }));
            }

            answer.Passed = answerRequest.Passed;
            answer.NotApplicable = answerRequest.NotApplicable;
            answer.Note = string.IsNullOrWhiteSpace(answerRequest.Note)
                ? null
                : answerRequest.Note.Trim();
        }

        db.Entry(inspection).Property(item => item.Status).IsModified = true;
        db.AuditEvents.Add(CreateAudit(
            inspection,
            "DraftSaved",
            currentUser.ActorUserId!,
            new { AnswerCount = request.Answers.Count }));
        await db.SaveChangesAsync(cancellationToken);
        return Ok(ToResponse(inspection));
    }

    [HttpPost("{id:guid}/submit")]
    [Authorize(Policy = BayCheckAuthorization.Access)]
    public async Task<ActionResult<InspectionResponse>> Submit(
        Guid id,
        SubmitInspectionRequest request,
        CancellationToken cancellationToken)
    {
        var inspection = await LoadInspectionAsync(id, cancellationToken);
        if (inspection is null)
            return NotFound();
        if (!await CanEditOwnInspectionAsync(inspection, cancellationToken))
            return Forbid();
        if (inspection.Status == InspectionStatus.Submitted)
            return Ok(ToResponse(inspection));

        if (!SetRowVersion(request.RowVersion, inspection))
        {
            return ValidationProblem(new ValidationProblemDetails(new Dictionary<string, string[]>
            {
                ["rowVersion"] = ["RowVersion must be a valid concurrency token."]
            }));
        }

        var invalidAnswers = inspection.Answers
            .Where(answer => !answer.Passed.HasValue && !answer.NotApplicable)
            .Select(answer => answer.QuestionSnapshot)
            .ToArray();
        if (invalidAnswers.Length > 0)
        {
            return ValidationProblem(new ValidationProblemDetails(new Dictionary<string, string[]>
            {
                ["answers"] = ["Every checklist item must be answered before submission."]
            }));
        }

        if (inspection.Answers.Any(answer =>
                answer.Passed == false
                && GetTemplateItem(inspection, answer.TemplateItemId).RequiresFailureEvidence))
        {
            return EvidenceNotSupported();
        }

        if (inspection.Answers.Any(answer =>
                answer.NotApplicable
                && (answer.Passed.HasValue
                    || GetResponseType(inspection, answer.TemplateItemId) != InspectionItemResponseType.PassFailNotApplicable)))
        {
            return ValidationProblem(new ValidationProblemDetails(new Dictionary<string, string[]>
            {
                ["answers"] = ["One or more not applicable answers are invalid for their checklist item."]
            }));
        }

        var failedWithoutNote = inspection.Answers.Any(answer =>
            answer.Passed == false
            && GetTemplateItem(inspection, answer.TemplateItemId).RequiresFailureNote
            && string.IsNullOrWhiteSpace(answer.Note));
        if (failedWithoutNote)
        {
            return ValidationProblem(new ValidationProblemDetails(new Dictionary<string, string[]>
            {
                ["answers"] = ["Some failed checklist items require a note."]
            }));
        }

        var now = DateTimeOffset.UtcNow;
        inspection.Status = InspectionStatus.Submitted;
        inspection.SubmittedAt = now;
        foreach (var answer in inspection.Answers.Where(item => item.Passed == false))
        {
            if (answer.CorrectiveAction is not null)
                continue;

            var action = new CorrectiveAction
            {
                OrganizationId = currentUser.OrganizationId,
                StoreId = inspection.StoreId,
                InspectionAnswerId = answer.Id,
                Severity = answer.SeveritySnapshot,
                DueDate = DefaultDueDate(answer.SeveritySnapshot, now),
                Store = inspection.Store
            };
            db.CorrectiveActions.Add(action);
            answer.CorrectiveAction = action;
        }

        db.AuditEvents.Add(CreateAudit(
            inspection,
            "Submitted",
            currentUser.ActorUserId!,
            new
            {
                FailedItems = inspection.Answers.Count(answer => answer.Passed == false),
                inspection.SubmittedAt
            }));
        await db.SaveChangesAsync(cancellationToken);
        return Ok(ToResponse(inspection));
    }

    [HttpGet("{id:guid}/audit")]
    [Authorize(Policy = BayCheckAuthorization.Access)]
    public async Task<ActionResult<IReadOnlyList<AuditEventResponse>>> GetAudit(
        Guid id,
        CancellationToken cancellationToken)
    {
        var inspection = await db.Inspections
            .AsNoTracking()
            .FirstOrDefaultAsync(item => item.Id == id, cancellationToken);
        if (inspection is null)
            return NotFound();
        if (!await storeAccess.CanAccessStoreAsync(
                inspection.StoreId,
                BayCheckRole.Technician,
                cancellationToken))
        {
            return NotFound();
        }

        var audit = await db.AuditEvents
            .AsNoTracking()
            .Where(item =>
                item.EntityType == nameof(Inspection)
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

    private async Task<Inspection?> LoadInspectionAsync(
        Guid id,
        CancellationToken cancellationToken) =>
        await db.Inspections
            .Include(item => item.Store)
            .Include(item => item.CreatedByUser)
            .Include(item => item.TemplateVersion)
                .ThenInclude(version => version.Items)
            .Include(item => item.Answers)
                .ThenInclude(answer => answer.CorrectiveAction)
            .FirstOrDefaultAsync(item => item.Id == id, cancellationToken);

    private async Task<Inspection?> LoadInspectionByKeyAsync(
        string idempotencyKey,
        CancellationToken cancellationToken) =>
        await db.Inspections
            .AsNoTracking()
            .Include(item => item.CreatedByUser)
            .Include(item => item.TemplateVersion)
                .ThenInclude(version => version.Items)
            .Include(item => item.Answers)
                .ThenInclude(answer => answer.CorrectiveAction)
            .FirstOrDefaultAsync(item => item.IdempotencyKey == idempotencyKey, cancellationToken);

    private async Task<bool> CanEditOwnInspectionAsync(
        Inspection inspection,
        CancellationToken cancellationToken)
    {
        var user = await storeAccess.GetCurrentUserAsync(cancellationToken);
        return user is not null
            && inspection.CreatedByUserId == user.Id
            && await storeAccess.CanAccessStoreAsync(
                inspection.StoreId,
                BayCheckRole.Technician,
                cancellationToken);
    }

    private AuditEvent CreateAudit(
        Inspection inspection,
        string action,
        string actorUserId,
        object summary) => new()
        {
            OrganizationId = currentUser.OrganizationId,
            StoreId = inspection.StoreId,
            EntityType = nameof(Inspection),
            EntityId = inspection.Id.ToString(),
            Action = action,
            ActorUserId = actorUserId,
            SummaryJson = JsonSerializer.Serialize(summary)
        };

    private static InspectionResponse ToResponse(Inspection inspection) => new(
        inspection.Id,
        inspection.StoreId,
        inspection.TemplateVersionId,
        inspection.CreatedByUser.DisplayName,
        inspection.Status,
        inspection.StartedAt,
        inspection.SubmittedAt,
        inspection.Answers.OrderBy(answer => answer.DisplayOrderSnapshot).Select(answer =>
            new InspectionAnswerResponse(
                answer.Id,
                answer.TemplateItemId,
                answer.QuestionSnapshot,
                GetResponseType(inspection, answer.TemplateItemId),
                GetTemplateItem(inspection, answer.TemplateItemId).RequiresFailureNote,
                answer.SeveritySnapshot,
                answer.DisplayOrderSnapshot,
                answer.Passed,
                answer.NotApplicable,
                answer.Note,
                answer.CorrectiveAction?.Id)).ToArray(),
        Convert.ToBase64String(inspection.RowVersion));

    private static InspectionItemResponseType GetResponseType(Inspection inspection, Guid itemId) =>
        GetTemplateItem(inspection, itemId).ResponseType;

    private static TemplateItem GetTemplateItem(Inspection inspection, Guid itemId) =>
        inspection.TemplateVersion.Items.Single(item => item.Id == itemId);

    private ConflictObjectResult EvidenceNotSupported() =>
        Conflict(new ProblemDetails
        {
            Title = "Failure evidence is not supported",
            Detail = "Choose a checklist version that does not require file evidence."
        });

    private static DateOnly DefaultDueDate(Severity severity, DateTimeOffset now) =>
        DateOnly.FromDateTime(now.UtcDateTime).AddDays(severity switch
        {
            Severity.High => 1,
            Severity.Medium => 7,
            _ => 14
        });

    private bool SetRowVersion(string? rowVersion, Inspection inspection)
    {
        if (string.IsNullOrWhiteSpace(rowVersion))
            return false;
        try
        {
            var bytes = Convert.FromBase64String(rowVersion);
            if (bytes.Length == 0)
                return false;
            db.Entry(inspection).Property(item => item.RowVersion).OriginalValue = bytes;
            return true;
        }
        catch (FormatException)
        {
            return false;
        }
    }
}
