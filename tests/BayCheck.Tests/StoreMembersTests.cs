using BayCheck.Api.Authentication;
using BayCheck.Api.Controllers;
using BayCheck.Core;
using BayCheck.Core.Entities;
using BayCheck.Infrastructure;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace BayCheck.Tests;

public class StoreMembersTests
{
    [Fact]
    public async Task ManagerSeesOnlyActiveMembersOfTheirStore()
    {
        var context = new TestOrganizationContext([BayCheckRoles.Manager]);
        var options = new DbContextOptionsBuilder<BayCheckDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        await using var db = new BayCheckDbContext(options, context);
        var store = new Store { OrganizationId = context.OrganizationId, Name = "Demo", Code = "DEMO" };
        var otherStore = new Store { OrganizationId = context.OrganizationId, Name = "Other", Code = "OTHER" };
        var manager = User(context.OrganizationId, "manager", "Manager");
        var technician = User(context.OrganizationId, "technician", "Technician");
        var inactive = User(context.OrganizationId, "inactive", "Inactive");
        var inactiveUser = User(context.OrganizationId, "disabled", "Disabled");
        inactiveUser.IsActive = false;
        var other = User(context.OrganizationId, "other", "Other");
        var otherTenant = Guid.NewGuid();
        var foreign = User(otherTenant, "foreign", "Foreign");
        db.StoreMemberships.AddRange(
            Membership(context.OrganizationId, store, manager, BayCheckRole.Manager),
            Membership(context.OrganizationId, store, technician, BayCheckRole.Technician),
            Membership(context.OrganizationId, store, inactive, BayCheckRole.Technician, false),
            Membership(context.OrganizationId, store, inactiveUser, BayCheckRole.Technician),
            Membership(otherTenant, store, foreign, BayCheckRole.Technician),
            Membership(context.OrganizationId, otherStore, other, BayCheckRole.Technician));
        await db.SaveChangesAsync();
        var controller = new StoresController(db, context, new StoreAccessService(db, context));

        var result = await controller.GetStoreMembers(store.Id, CancellationToken.None);

        var ok = Assert.IsType<OkObjectResult>(result.Result);
        var members = Assert.IsAssignableFrom<IReadOnlyList<StoreMemberResponse>>(ok.Value);
        Assert.Equal(["Manager", "Technician"], members.Select(member => member.DisplayName));
    }

    [Fact]
    public async Task TechnicianCannotListStoreMembers()
    {
        var context = new TestOrganizationContext([BayCheckRoles.Technician]);
        var options = new DbContextOptionsBuilder<BayCheckDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        await using var db = new BayCheckDbContext(options, context);
        var controller = new StoresController(db, context, new StoreAccessService(db, context));

        var result = await controller.GetStoreMembers(Guid.NewGuid(), CancellationToken.None);

        Assert.IsType<ForbidResult>(result.Result);
    }

    [Fact]
    public async Task ManagerNeedsManagerMembershipInTheRequestedStore()
    {
        var context = new TestOrganizationContext([BayCheckRoles.Manager]);
        var options = new DbContextOptionsBuilder<BayCheckDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        await using var db = new BayCheckDbContext(options, context);
        var store = new Store { OrganizationId = context.OrganizationId, Name = "Demo", Code = "DEMO" };
        var manager = User(context.OrganizationId, "manager", "Manager");
        db.StoreMemberships.Add(Membership(context.OrganizationId, store, manager, BayCheckRole.Technician));
        await db.SaveChangesAsync();
        var controller = new StoresController(db, context, new StoreAccessService(db, context));

        var result = await controller.GetStoreMembers(store.Id, CancellationToken.None);

        Assert.IsType<ForbidResult>(result.Result);
    }

    private static BayCheckUser User(Guid organizationId, string objectId, string name) => new()
    {
        OrganizationId = organizationId,
        EntraObjectId = objectId,
        DisplayName = name,
        Email = $"{objectId}@example.com"
    };

    private static StoreMembership Membership(
        Guid organizationId, Store store, BayCheckUser user, BayCheckRole role, bool active = true) => new()
    {
        OrganizationId = organizationId,
        StoreId = store.Id,
        Store = store,
        UserId = user.Id,
        User = user,
        Role = role,
        IsActive = active
    };

    private sealed class TestOrganizationContext(IReadOnlyList<string> roles) : IOrganizationContext
    {
        public Guid OrganizationId { get; } = Guid.NewGuid();
        public string ActorUserId => "manager";
        public string Email => "manager@example.com";
        public string DisplayName => "Manager";
        public IReadOnlyList<string> EntraRoles { get; } = roles;
    }
}
