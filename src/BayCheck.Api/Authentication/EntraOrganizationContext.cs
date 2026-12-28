using System.Security.Claims;
using BayCheck.Infrastructure;

namespace BayCheck.Api.Authentication;

public sealed class EntraOrganizationContext(
    IHttpContextAccessor httpContextAccessor) : IOrganizationContext
{
    private ClaimsPrincipal? Principal => httpContextAccessor.HttpContext?.User;

    public Guid OrganizationId =>
        Guid.TryParse(Principal?.FindFirstValue("tid"), out var id) ? id : Guid.Empty;

    public string? ActorUserId => Principal is null ? null : EntraClaims.GetActorUserId(Principal);

    public string? Email => Principal is null ? null : EntraClaims.GetActorUserEmail(Principal);

    public string DisplayName =>
        Principal?.FindFirstValue("name")
        ?? Principal?.FindFirstValue(ClaimTypes.Name)
        ?? Email
        ?? "BayCheck user";

    public IReadOnlyList<string> EntraRoles =>
        Principal?.FindAll("roles").Select(claim => claim.Value).Distinct().ToArray() ?? [];
}

public static class EntraClaims
{
    public static string? GetActorUserId(ClaimsPrincipal principal) =>
        principal.FindFirstValue("oid") ?? principal.FindFirstValue("sub");

    public static string? GetActorUserEmail(ClaimsPrincipal principal)
    {
        var email = principal.FindFirstValue(ClaimTypes.Email)
            ?? principal.FindFirstValue("email");
        if (string.IsNullOrWhiteSpace(email))
        {
            var userName = principal.FindFirstValue("preferred_username")
                ?? principal.FindFirstValue("upn");
            email = userName?.Contains('@') == true ? userName : null;
        }

        return string.IsNullOrWhiteSpace(email) ? null : email.Trim();
    }
}
