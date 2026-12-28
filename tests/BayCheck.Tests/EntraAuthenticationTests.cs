using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using BayCheck.Api.Authentication;

namespace BayCheck.Tests;

public class EntraAuthenticationTests
{
    [Fact]
    public void OrganizationContextUsesSignedTenantClaimInsteadOfRequestHeader()
    {
        var organizationId = Guid.NewGuid();
        var context = new DefaultHttpContext();
        context.Request.Headers["X-Organization-Id"] = Guid.NewGuid().ToString();
        context.User = CreatePrincipal(
            new Claim("tid", organizationId.ToString()),
            new Claim("oid", "entra-object-id"));
        var accessor = new HttpContextAccessor { HttpContext = context };

        var organizationContext = new EntraOrganizationContext(accessor);

        Assert.Equal(organizationId, organizationContext.OrganizationId);
        Assert.Equal("entra-object-id", organizationContext.ActorUserId);
    }

    [Fact]
    public void OrganizationContextReturnsEmptyForMissingOrInvalidTenantClaim()
    {
        var context = new DefaultHttpContext();
        var accessor = new HttpContextAccessor { HttpContext = context };

        var organizationContext = new EntraOrganizationContext(accessor);

        Assert.Equal(Guid.Empty, organizationContext.OrganizationId);
    }

    [Fact]
    public void ActorIdPrefersEntraObjectIdAndFallsBackToSubject()
    {
        var principal = CreatePrincipal(
            new Claim("oid", "entra-object-id"),
            new Claim("sub", "subject-id"));

        Assert.Equal("entra-object-id", EntraClaims.GetActorUserId(principal));

        var subjectPrincipal = CreatePrincipal(new Claim("sub", "subject-id"));
        Assert.Equal("subject-id", EntraClaims.GetActorUserId(subjectPrincipal));
    }

    [Fact]
    public void ActorEmailUsesEmailClaimOrEmailFormattedUsername()
    {
        var emailPrincipal = CreatePrincipal(new Claim("email", "creator@example.com "));
        var usernamePrincipal = CreatePrincipal(new Claim("preferred_username", "creator@example.com"));
        var nonEmailPrincipal = CreatePrincipal(new Claim("preferred_username", "creator"));

        Assert.Equal("creator@example.com", EntraClaims.GetActorUserEmail(emailPrincipal));
        Assert.Equal("creator@example.com", EntraClaims.GetActorUserEmail(usernamePrincipal));
        Assert.Null(EntraClaims.GetActorUserEmail(nonEmailPrincipal));
    }

    [Fact]
    public async Task RolePoliciesRequireOrganizationActorAndTheExpectedAppRole()
    {
        using var services = new ServiceCollection()
            .AddLogging()
            .AddAuthorization(BayCheckAuthorization.AddPolicies)
            .BuildServiceProvider();
        var authorization = services.GetRequiredService<IAuthorizationService>();
        var technician = CreatePrincipal(
            new Claim("tid", Guid.NewGuid().ToString()),
            new Claim("oid", "technician"),
            new Claim("roles", BayCheckRoles.Technician));

        Assert.True((await authorization.AuthorizeAsync(
            technician, resource: null, BayCheckAuthorization.Access)).Succeeded);
        Assert.False((await authorization.AuthorizeAsync(
            technician, resource: null, BayCheckAuthorization.Manager)).Succeeded);

        var missingOrganization = CreatePrincipal(
            new Claim("oid", "admin"),
            new Claim("roles", BayCheckRoles.Admin));
        Assert.False((await authorization.AuthorizeAsync(
            missingOrganization, resource: null, BayCheckAuthorization.Admin)).Succeeded);
    }

    private static ClaimsPrincipal CreatePrincipal(params Claim[] claims) =>
        new(new ClaimsIdentity(claims, "Bearer", "name", "roles"));
}
