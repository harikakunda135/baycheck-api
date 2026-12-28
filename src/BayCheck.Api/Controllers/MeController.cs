using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using BayCheck.Api.Authentication;
using BayCheck.Core;
using BayCheck.Infrastructure;

namespace BayCheck.Api.Controllers;

[ApiController]
[Route("api/me")]
public sealed class MeController(
    IStoreAccessService storeAccess,
    IOrganizationContext currentUser) : ControllerBase
{
    [HttpGet]
    [Authorize(Policy = BayCheckAuthorization.Access)]
    public async Task<ActionResult<CurrentUserResponse>> Get(CancellationToken cancellationToken)
    {
        var user = await storeAccess.GetCurrentUserAsync(cancellationToken);
        if (user is null)
            return Forbid();

        var memberships = await storeAccess.GetMembershipsAsync(cancellationToken);
        var stores = memberships
            .OrderBy(membership => membership.Store.Name)
            .Select(membership => new StoreResponse(
                membership.Store.Id,
                membership.Store.Name,
                membership.Store.Code,
                membership.Role))
            .ToArray();

        return Ok(new CurrentUserResponse(
            user.Id,
            user.DisplayName,
            user.Email,
            currentUser.EntraRoles,
            stores));
    }
}
