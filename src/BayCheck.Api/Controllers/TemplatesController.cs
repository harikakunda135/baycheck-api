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
[Route("api/templates")]
public sealed class TemplatesController(
    BayCheckDbContext db,
    IOrganizationContext currentUser) : ControllerBase
{
    [HttpGet]
    [Authorize(Policy = BayCheckAuthorization.Access)]
    public async Task<ActionResult<IReadOnlyList<TemplateResponse>>> Get(
        CancellationToken cancellationToken)
    {
        var templates = await db.Templates
            .AsNoTracking()
            .Where(template => template.IsActive)
            .OrderBy(template => template.Name)
            .ToListAsync(cancellationToken);
        var templateIds = templates.Select(template => template.Id).ToArray();
        var publishedVersions = await db.TemplateVersions
            .AsNoTracking()
            .Include(version => version.Items)
            .Where(version =>
                templateIds.Contains(version.TemplateId)
                && version.Status == TemplateVersionStatus.Published)
            .OrderByDescending(version => version.Version)
            .ToListAsync(cancellationToken);

        return Ok(templates.Select(template => new TemplateResponse(
            template.Id,
            template.Name,
            template.Description,
            template.IsActive,
            publishedVersions
                .Where(version => version.TemplateId == template.Id)
                .Take(1)
                .Select(ToVersionResponse)
                .ToArray())));
    }

    [HttpGet("{templateId:guid}/versions")]
    [Authorize(Policy = BayCheckAuthorization.Admin)]
    public async Task<ActionResult<IReadOnlyList<TemplateVersionResponse>>> GetVersions(
        Guid templateId,
        CancellationToken cancellationToken)
    {
        var templateExists = await db.Templates.AnyAsync(
            template => template.Id == templateId,
            cancellationToken);
        if (!templateExists)
            return NotFound();

        var versions = await db.TemplateVersions
            .AsNoTracking()
            .Include(version => version.Items)
            .Where(version => version.TemplateId == templateId)
            .OrderByDescending(version => version.Version)
            .ToListAsync(cancellationToken);

        return Ok(versions.Select(ToVersionResponse).ToArray());
    }

    [HttpPost]
    [Authorize(Policy = BayCheckAuthorization.Admin)]
    public async Task<ActionResult<TemplateResponse>> Create(
        CreateTemplateRequest request,
        CancellationToken cancellationToken)
    {
        var validation = ValidateVersion(request.Items);
        if (validation is not null)
            return ValidationProblem(validation);

        var name = request.Name.Trim();
        if (name.Length is < 1 or > 200)
        {
            return ValidationProblem(new ValidationProblemDetails(new Dictionary<string, string[]>
            {
                ["name"] = ["Template name must be between 1 and 200 characters."]
            }));
        }

        if (await db.Templates.AnyAsync(template => template.Name == name, cancellationToken))
        {
            return Conflict(new ProblemDetails
            {
                Title = "Template name already exists",
                Detail = $"A template named '{name}' already exists in this organization."
            });
        }

        var template = new InspectionTemplate
        {
            OrganizationId = currentUser.OrganizationId,
            Name = name,
            Description = request.Description?.Trim()
        };
        var version = NewVersion(template, 1, request.Items);
        db.Templates.Add(template);
        db.TemplateVersions.Add(version);
        db.AuditEvents.Add(CreateAudit(
            nameof(InspectionTemplate),
            template.Id,
            "Created",
            currentUser.ActorUserId!,
            new { template.Name, version.Version }));

        await db.SaveChangesAsync(cancellationToken);
        return Created(
            $"/api/templates/{template.Id}",
            ToResponse(template, [version]));
    }

    [HttpPost("{templateId:guid}/versions")]
    [Authorize(Policy = BayCheckAuthorization.Admin)]
    public async Task<ActionResult<TemplateVersionResponse>> CreateVersion(
        Guid templateId,
        CreateTemplateVersionRequest request,
        CancellationToken cancellationToken)
    {
        var validation = ValidateVersion(request.Items);
        if (validation is not null)
            return ValidationProblem(validation);

        var template = await db.Templates.FirstOrDefaultAsync(
            item => item.Id == templateId,
            cancellationToken);
        if (template is null)
            return NotFound();

        var nextVersion = await db.TemplateVersions
            .Where(item => item.TemplateId == templateId)
            .MaxAsync(item => (int?)item.Version, cancellationToken) + 1 ?? 1;
        var version = NewVersion(template, nextVersion, request.Items);
        db.TemplateVersions.Add(version);
        db.AuditEvents.Add(CreateAudit(
            nameof(TemplateVersion),
            version.Id,
            "Created",
            currentUser.ActorUserId!,
            new { TemplateId = templateId, version.Version }));

        await db.SaveChangesAsync(cancellationToken);
        return Created(
            $"/api/templates/{templateId}/versions",
            ToVersionResponse(version));
    }

    [HttpPut("{templateId:guid}/versions/{versionId:guid}")]
    [Authorize(Policy = BayCheckAuthorization.Admin)]
    public async Task<ActionResult<TemplateVersionResponse>> UpdateDraft(
        Guid templateId,
        Guid versionId,
        UpdateTemplateVersionRequest request,
        CancellationToken cancellationToken)
    {
        var validation = ValidateVersion(request.Items);
        if (validation is not null)
            return ValidationProblem(validation);

        var version = await db.TemplateVersions
            .Include(item => item.Items)
            .Include(item => item.Template)
            .FirstOrDefaultAsync(
                item => item.Id == versionId && item.TemplateId == templateId,
                cancellationToken);
        if (version is null)
            return NotFound();
        if (version.Status != TemplateVersionStatus.Draft)
            return Conflict(new ProblemDetails
            {
                Title = "Version cannot be edited",
                Detail = "Only draft template versions can be edited."
            });
        if (!TrySetRowVersion(request.RowVersion, version))
            return ValidationProblem(new ValidationProblemDetails(new Dictionary<string, string[]>
            {
                ["rowVersion"] = ["RowVersion must be a valid concurrency token."]
            }));
        if (!db.Entry(version).Property(item => item.RowVersion).OriginalValue.SequenceEqual(version.RowVersion))
            return Conflict(new ProblemDetails
            {
                Title = "Template version changed",
                Detail = "Reload the draft before editing it again."
            });

        if (request.Name is not null)
        {
            var name = request.Name.Trim();
            if (name.Length is < 1 or > 200 || request.Description?.Trim().Length > 1000)
                return ValidationProblem(new ValidationProblemDetails(new Dictionary<string, string[]>
                {
                    ["name"] = ["Enter a template name and description within the field limits."]
                }));
            if (await db.TemplateVersions.AnyAsync(
                    item => item.TemplateId == templateId && item.Id != versionId,
                    cancellationToken))
                return Conflict(new ProblemDetails
                {
                    Title = "Template details cannot be edited",
                    Detail = "Template details can only be changed when this is the only version."
                });
            if (await db.Templates.AnyAsync(
                    item => item.Name == name && item.Id != templateId,
                    cancellationToken))
                return Conflict(new ProblemDetails
                {
                    Title = "Template name already exists",
                    Detail = $"A template named '{name}' already exists in this organization."
                });
            version.Template.Name = name;
            version.Template.Description = request.Description?.Trim();
        }

        var requestedOrders = request.Items.Select(item => item.DisplayOrder).ToHashSet();
        db.TemplateItems.RemoveRange(version.Items.Where(item => !requestedOrders.Contains(item.DisplayOrder)));
        foreach (var item in request.Items)
        {
            var existing = version.Items.SingleOrDefault(current => current.DisplayOrder == item.DisplayOrder);
            if (existing is null)
            {
                existing = new TemplateItem
                {
                    OrganizationId = currentUser.OrganizationId,
                    TemplateVersionId = version.Id,
                    DisplayOrder = item.DisplayOrder,
                    Question = item.Question.Trim()
                };
                version.Items.Add(existing);
                db.TemplateItems.Add(existing);
            }

            existing.Question = item.Question.Trim();
            existing.Instructions = item.Instructions?.Trim();
            existing.ResponseType = item.ResponseType;
            existing.DefaultSeverity = item.DefaultSeverity;
            existing.RequiresFailureNote = item.RequiresFailureNote;
            existing.RequiresFailureEvidence = item.RequiresFailureEvidence;
        }

        // Updating the parent advances its rowversion and guards the item changes.
        db.Entry(version).Property(item => item.Status).IsModified = true;
        db.AuditEvents.Add(CreateAudit(
            nameof(TemplateVersion),
            version.Id,
            "DraftUpdated",
            currentUser.ActorUserId!,
            new { TemplateId = templateId, ItemCount = request.Items.Count }));
        await db.SaveChangesAsync(cancellationToken);
        return Ok(ToVersionResponse(version));
    }

    [HttpPost("{templateId:guid}/versions/{versionId:guid}/publish")]
    [Authorize(Policy = BayCheckAuthorization.Admin)]
    public async Task<ActionResult<TemplateVersionResponse>> Publish(
        Guid templateId,
        Guid versionId,
        PublishTemplateVersionRequest request,
        CancellationToken cancellationToken)
    {
        var version = await db.TemplateVersions
            .Include(item => item.Items)
            .FirstOrDefaultAsync(
                item => item.Id == versionId && item.TemplateId == templateId,
                cancellationToken);
        if (version is null)
            return NotFound();
        if (version.Status != TemplateVersionStatus.Draft)
            return Conflict(new ProblemDetails
            {
                Title = "Version cannot be published",
                Detail = "Only draft template versions can be published."
            });
        if (version.Items.Any(item => item.RequiresFailureEvidence))
        {
            return Conflict(new ProblemDetails
            {
                Title = "Failure evidence is not supported",
                Detail = "Remove file-evidence requirements before publishing this template."
            });
        }

        if (!TrySetRowVersion(request.RowVersion, version))
        {
            return ValidationProblem(new ValidationProblemDetails(new Dictionary<string, string[]>
            {
                ["rowVersion"] = ["RowVersion must be a valid concurrency token."]
            }));
        }

        var publishedVersions = await db.TemplateVersions
            .Where(item =>
                item.TemplateId == templateId
                && item.Status == TemplateVersionStatus.Published
                && item.Id != version.Id)
            .ToListAsync(cancellationToken);
        foreach (var published in publishedVersions)
            published.Status = TemplateVersionStatus.Retired;

        version.Status = TemplateVersionStatus.Published;
        version.PublishedAt = DateTimeOffset.UtcNow;
        version.PublishedByUserId = currentUser.ActorUserId;
        db.AuditEvents.Add(CreateAudit(
            nameof(TemplateVersion),
            version.Id,
            "Published",
            currentUser.ActorUserId!,
            new { version.Version, PreviousPublishedVersionIds = publishedVersions.Select(item => item.Id) }));

        await db.SaveChangesAsync(cancellationToken);
        return Ok(ToVersionResponse(version));
    }

    private TemplateVersion NewVersion(
        InspectionTemplate template,
        int versionNumber,
        IReadOnlyList<TemplateItemRequest> items)
    {
        var version = new TemplateVersion
        {
            OrganizationId = currentUser.OrganizationId,
            TemplateId = template.Id,
            Version = versionNumber,
            Template = template
        };
        version.Items = items.Select(item => new TemplateItem
        {
            OrganizationId = currentUser.OrganizationId,
            TemplateVersionId = version.Id,
            DisplayOrder = item.DisplayOrder,
            Question = item.Question.Trim(),
            Instructions = item.Instructions?.Trim(),
            ResponseType = item.ResponseType,
            DefaultSeverity = item.DefaultSeverity,
            RequiresFailureNote = item.RequiresFailureNote,
            RequiresFailureEvidence = item.RequiresFailureEvidence
        }).ToList();
        return version;
    }

    private static ValidationProblemDetails? ValidateVersion(
        IReadOnlyList<TemplateItemRequest> items)
    {
        var errors = new Dictionary<string, string[]>();
        if (items.Count == 0)
            errors["items"] = ["A template version requires at least one item."];
        if (items.Any(item => item.DisplayOrder <= 0))
            errors["displayOrder"] = ["Display order must be greater than zero."];
        if (items.GroupBy(item => item.DisplayOrder).Any(group => group.Count() > 1))
            errors["displayOrder"] = ["Display order values must be unique."];
        if (items.Any(item => string.IsNullOrWhiteSpace(item.Question)))
            errors["question"] = ["Every template item requires a question."];
        if (items.Any(item => item.Question?.Trim().Length > 500))
            errors["question"] = ["Template item questions cannot exceed 500 characters."];
        if (items.Any(item => item.Instructions?.Trim().Length > 2000))
            errors["instructions"] = ["Template item instructions cannot exceed 2000 characters."];
        if (items.Any(item => !Enum.IsDefined(item.ResponseType)))
            errors["responseType"] = ["A valid item response type is required."];
        if (items.Any(item => !Enum.IsDefined(item.DefaultSeverity)))
            errors["severity"] = ["A valid default severity is required."];
        if (items.Any(item => item.RequiresFailureEvidence))
            errors["requiresFailureEvidence"] = ["File-evidence requirements are not supported yet."];

        return errors.Count == 0 ? null : new ValidationProblemDetails(errors);
    }

    private bool TrySetRowVersion(string value, TemplateVersion version)
    {
        try
        {
            var rowVersion = Convert.FromBase64String(value);
            if (rowVersion.Length == 0)
                return false;
            db.Entry(version).Property(item => item.RowVersion).OriginalValue = rowVersion;
            return true;
        }
        catch (FormatException)
        {
            return false;
        }
    }

    private static TemplateResponse ToResponse(
        InspectionTemplate template,
        IReadOnlyList<TemplateVersion> versions) => new(
            template.Id,
            template.Name,
            template.Description,
            template.IsActive,
            versions.Select(ToVersionResponse).ToArray());

    private static TemplateVersionResponse ToVersionResponse(TemplateVersion version) => new(
        version.Id,
        version.Version,
        version.Status,
        version.PublishedAt,
        version.Items.OrderBy(item => item.DisplayOrder).Select(item => new TemplateItemResponse(
            item.Id,
            item.DisplayOrder,
            item.Question,
            item.Instructions,
            item.ResponseType,
            item.DefaultSeverity,
            item.RequiresFailureNote,
            item.RequiresFailureEvidence)).ToArray(),
        Convert.ToBase64String(version.RowVersion));

    private AuditEvent CreateAudit(
        string entityType,
        Guid entityId,
        string action,
        string actorUserId,
        object summary) => new()
        {
            OrganizationId = currentUser.OrganizationId,
            EntityType = entityType,
            EntityId = entityId.ToString(),
            Action = action,
            ActorUserId = actorUserId,
            SummaryJson = JsonSerializer.Serialize(summary)
        };
}
