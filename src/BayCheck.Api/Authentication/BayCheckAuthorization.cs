using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using BayCheck.Infrastructure;
using BayCheck.Core.Entities;

namespace BayCheck.Api.Authentication;

public static class BayCheckRoles
{
    public const string Technician = "BayCheck.Technician";
    public const string Manager = "BayCheck.Manager";
    public const string Admin = "BayCheck.Admin";
}

public static class BayCheckAuthorization
{
    public const string Access = "BayCheck.Access";
    public const string Manager = "BayCheck.Manager";
    public const string Admin = "BayCheck.Admin";

    public static void AddPolicies(AuthorizationOptions options)
    {
        options.FallbackPolicy = new AuthorizationPolicyBuilder()
            .RequireAuthenticatedUser()
            .Build();

        AddRolePolicy(options, Access, BayCheckRoles.Technician, BayCheckRoles.Manager, BayCheckRoles.Admin);
        AddRolePolicy(options, Manager, BayCheckRoles.Manager, BayCheckRoles.Admin);
        AddRolePolicy(options, Admin, BayCheckRoles.Admin);
    }

    public static bool HasRole(IOrganizationContext context, BayCheckRole role) =>
        role switch
        {
            BayCheckRole.Technician => context.EntraRoles.Any(value =>
                value is BayCheckRoles.Technician or BayCheckRoles.Manager or BayCheckRoles.Admin),
            BayCheckRole.Manager => context.EntraRoles.Any(value =>
                value is BayCheckRoles.Manager or BayCheckRoles.Admin),
            BayCheckRole.Admin => context.EntraRoles.Contains(BayCheckRoles.Admin),
            _ => false
        };

    private static void AddRolePolicy(
        AuthorizationOptions options,
        string policyName,
        params string[] roles)
    {
        options.AddPolicy(policyName, policy =>
            policy.RequireAuthenticatedUser()
                .RequireAssertion(context =>
                    Guid.TryParse(context.User.FindFirst("tid")?.Value, out _)
                    && !string.IsNullOrWhiteSpace(
                        context.User.FindFirst("oid")?.Value
                        ?? context.User.FindFirst("sub")?.Value))
                .RequireRole(roles));
    }
}

public interface IStoreAccessService
{
    Task<BayCheckUser?> GetCurrentUserAsync(CancellationToken cancellationToken);
    Task<IReadOnlyList<StoreMembership>> GetMembershipsAsync(CancellationToken cancellationToken);
    Task<bool> CanAccessStoreAsync(
        Guid storeId,
        BayCheckRole minimumRole,
        CancellationToken cancellationToken);
}

public sealed class StoreAccessService(
    BayCheckDbContext db,
    IOrganizationContext currentUser) : IStoreAccessService
{
    public Task<BayCheckUser?> GetCurrentUserAsync(CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(currentUser.ActorUserId))
            return Task.FromResult<BayCheckUser?>(null);

        return db.Users.AsNoTracking()
            .FirstOrDefaultAsync(
                user => user.EntraObjectId == currentUser.ActorUserId && user.IsActive,
                cancellationToken);
    }

    public async Task<IReadOnlyList<StoreMembership>> GetMembershipsAsync(
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(currentUser.ActorUserId))
            return [];

        return await db.StoreMemberships
            .AsNoTracking()
            .Include(membership => membership.Store)
            .Where(membership =>
                membership.IsActive
                && membership.Store.IsActive
                && membership.User.IsActive
                && membership.User.EntraObjectId == currentUser.ActorUserId)
            .ToListAsync(cancellationToken);
    }

    public async Task<bool> CanAccessStoreAsync(
        Guid storeId,
        BayCheckRole minimumRole,
        CancellationToken cancellationToken)
    {
        if (!BayCheckAuthorization.HasRole(currentUser, minimumRole)
            || string.IsNullOrWhiteSpace(currentUser.ActorUserId))
        {
            return false;
        }

        var membershipRole = await db.StoreMemberships
            .AsNoTracking()
            .Where(membership =>
                membership.StoreId == storeId
                && membership.IsActive
                && membership.Store.IsActive
                && membership.User.IsActive
                && membership.User.EntraObjectId == currentUser.ActorUserId)
            .Select(membership => (BayCheckRole?)membership.Role)
            .FirstOrDefaultAsync(cancellationToken);

        return membershipRole.HasValue && membershipRole.Value >= minimumRole;
    }
}
