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
public sealed class StoresController(
    BayCheckDbContext db,
    IOrganizationContext currentUser,
    IStoreAccessService storeAccess) : ControllerBase
{
    [HttpGet("api/stores")]
    [Authorize(Policy = BayCheckAuthorization.Access)]
    public async Task<ActionResult<IReadOnlyList<StoreResponse>>> GetStores(
        CancellationToken cancellationToken)
    {
        var memberships = await storeAccess.GetMembershipsAsync(cancellationToken);
        return Ok(memberships
            .OrderBy(membership => membership.Store.Name)
            .Select(membership => new StoreResponse(
                membership.Store.Id,
                membership.Store.Name,
                membership.Store.Code,
                membership.Role))
            .ToArray());
    }

    [HttpGet("api/stores/{storeId:guid}/members")]
    [Authorize(Policy = BayCheckAuthorization.Manager)]
    public async Task<ActionResult<IReadOnlyList<StoreMemberResponse>>> GetStoreMembers(
        Guid storeId,
        CancellationToken cancellationToken)
    {
        if (!await storeAccess.CanAccessStoreAsync(storeId, BayCheckRole.Manager, cancellationToken))
            return Forbid();

        var members = await db.StoreMemberships
            .AsNoTracking()
            .Where(membership =>
                membership.StoreId == storeId
                && membership.IsActive
                && membership.Store.IsActive
                && membership.User.IsActive)
            .OrderBy(membership => membership.User.DisplayName)
            .Select(membership => new StoreMemberResponse(
                membership.UserId,
                membership.User.DisplayName,
                membership.Role))
            .ToListAsync(cancellationToken);

        return Ok(members);
    }

    [HttpGet("api/admin/stores")]
    [Authorize(Policy = BayCheckAuthorization.Admin)]
    public async Task<ActionResult<IReadOnlyList<StoreResponse>>> GetAdminStores(
        CancellationToken cancellationToken)
    {
        var stores = await db.Stores
            .AsNoTracking()
            .OrderBy(store => store.Name)
            .Select(store => new StoreResponse(store.Id, store.Name, store.Code, BayCheckRole.Admin))
            .ToListAsync(cancellationToken);

        return Ok(stores);
    }

    [HttpPost("api/admin/stores")]
    [Authorize(Policy = BayCheckAuthorization.Admin)]
    public async Task<ActionResult<StoreResponse>> Create(
        CreateStoreRequest request,
        CancellationToken cancellationToken)
    {
        var name = request.Name.Trim();
        var code = request.Code.Trim().ToUpperInvariant();
        var validation = ValidateStore(name, code);
        if (validation is not null)
            return ValidationProblem(validation);

        if (await db.Stores.AnyAsync(store => store.Code == code, cancellationToken))
        {
            return Conflict(new ProblemDetails
            {
                Title = "Store code already exists",
                Detail = $"Store code '{code}' is already in use for this organization."
            });
        }

        if (!await db.Organizations.AnyAsync(
                organization => organization.Id == currentUser.OrganizationId,
                cancellationToken))
        {
            db.Organizations.Add(new Organization
            {
                Id = currentUser.OrganizationId,
                Name = currentUser.DisplayName
            });
        }

        var store = new Store
        {
            OrganizationId = currentUser.OrganizationId,
            Name = name,
            Code = code
        };
        db.Stores.Add(store);
        db.AuditEvents.Add(CreateAudit(
            nameof(Store),
            store.Id.ToString(),
            "Created",
            currentUser.ActorUserId!,
            new { store.Name, store.Code }));

        await db.SaveChangesAsync(cancellationToken);
        return CreatedAtAction(
            nameof(GetAdminStores),
            new StoreResponse(store.Id, store.Name, store.Code, BayCheckRole.Admin));
    }

    [HttpPut("api/admin/stores/{storeId:guid}/memberships")]
    [Authorize(Policy = BayCheckAuthorization.Admin)]
    public async Task<IActionResult> UpsertMembership(
        Guid storeId,
        StoreMembershipRequest request,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.EntraObjectId)
            || string.IsNullOrWhiteSpace(request.DisplayName)
            || string.IsNullOrWhiteSpace(request.Email))
        {
            return ValidationProblem(new ValidationProblemDetails(new Dictionary<string, string[]>
            {
                ["membership"] = ["Entra object ID, display name, and email are required."]
            }));
        }
        if (!Enum.IsDefined(request.Role))
        {
            return ValidationProblem(new ValidationProblemDetails(new Dictionary<string, string[]>
            {
                ["role"] = ["A valid BayCheck store role is required."]
            }));
        }

        var store = await db.Stores.FirstOrDefaultAsync(item => item.Id == storeId, cancellationToken);
        if (store is null)
            return NotFound();

        var entraObjectId = request.EntraObjectId.Trim();
        var user = await db.Users.FirstOrDefaultAsync(
            item => item.EntraObjectId == entraObjectId,
            cancellationToken);
        if (user is null)
        {
            user = new BayCheckUser
            {
                OrganizationId = currentUser.OrganizationId,
                EntraObjectId = entraObjectId,
                DisplayName = request.DisplayName.Trim(),
                Email = request.Email.Trim()
            };
            db.Users.Add(user);
        }
        else
        {
            user.DisplayName = request.DisplayName.Trim();
            user.Email = request.Email.Trim();
            user.IsActive = true;
        }

        var membership = await db.StoreMemberships.FirstOrDefaultAsync(
            item => item.StoreId == storeId && item.UserId == user.Id,
            cancellationToken);
        if (membership is null)
        {
            membership = new StoreMembership
            {
                OrganizationId = currentUser.OrganizationId,
                UserId = user.Id,
                StoreId = storeId,
                Role = request.Role,
                IsActive = request.IsActive,
                User = user
            };
            db.StoreMemberships.Add(membership);
        }
        else
        {
            membership.Role = request.Role;
            membership.IsActive = request.IsActive;
        }

        db.AuditEvents.Add(CreateAudit(
            nameof(StoreMembership),
            membership.Id.ToString(),
            "Upserted",
            currentUser.ActorUserId!,
            new { storeId, user.EntraObjectId, request.Role, request.IsActive }));

        await db.SaveChangesAsync(cancellationToken);
        return Ok();
    }

    private static ValidationProblemDetails? ValidateStore(string name, string code)
    {
        var errors = new Dictionary<string, string[]>();
        if (name.Length is < 1 or > 200)
            errors["name"] = ["Store name must be between 1 and 200 characters."];
        if (code.Length is < 1 or > 50)
            errors["code"] = ["Store code must be between 1 and 50 characters."];
        return errors.Count == 0 ? null : new ValidationProblemDetails(errors);
    }

    private AuditEvent CreateAudit(
        string entityType,
        string entityId,
        string action,
        string actorUserId,
        object summary) => new()
        {
            OrganizationId = currentUser.OrganizationId,
            EntityType = entityType,
            EntityId = entityId,
            Action = action,
            ActorUserId = actorUserId,
            SummaryJson = JsonSerializer.Serialize(summary)
        };
}
