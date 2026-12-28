using Microsoft.EntityFrameworkCore;
using BayCheck.Api.Authentication;
using BayCheck.Core.Entities;
using BayCheck.Infrastructure;

namespace BayCheck.Tests;

public class StoreAccessServiceTests
{
    [Fact]
    public async Task ManagerCanAccessOnlyStoresWithAnActiveMatchingMembership()
    {
        var organizationId = Guid.NewGuid();
        var actorId = "entra-manager";
        var context = new TestOrganizationContext(
            organizationId,
            actorId,
            [BayCheckRoles.Manager]);
        var options = new DbContextOptionsBuilder<BayCheckDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        await using var db = new BayCheckDbContext(options, context);
        var user = new BayCheckUser
        {
            OrganizationId = organizationId,
            EntraObjectId = actorId,
            DisplayName = "Mina Manager",
            Email = "mina@example.com"
        };
        var allowedStore = new Store
        {
            OrganizationId = organizationId,
            Name = "North Bay",
            Code = "NORTH"
        };
        var otherStore = new Store
        {
            OrganizationId = organizationId,
            Name = "Downtown",
            Code = "DOWNTOWN"
        };
        db.Users.Add(user);
        db.Stores.AddRange(allowedStore, otherStore);
        db.StoreMemberships.Add(new StoreMembership
        {
            OrganizationId = organizationId,
            UserId = user.Id,
            StoreId = allowedStore.Id,
            Role = BayCheckRole.Manager,
            User = user,
            Store = allowedStore
        });
        await db.SaveChangesAsync();
        var access = new StoreAccessService(db, context);

        Assert.True(await access.CanAccessStoreAsync(
            allowedStore.Id,
            BayCheckRole.Manager,
            CancellationToken.None));
        Assert.False(await access.CanAccessStoreAsync(
            otherStore.Id,
            BayCheckRole.Technician,
            CancellationToken.None));
    }

    [Fact]
    public async Task OrganizationQueryFilterHidesAnotherOrganizationsStore()
    {
        var organizationId = Guid.NewGuid();
        var context = new TestOrganizationContext(
            organizationId,
            "entra-user",
            [BayCheckRoles.Technician]);
        var options = new DbContextOptionsBuilder<BayCheckDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString())
            .Options;
        await using (var writer = new BayCheckDbContext(options, new BypassOrganizationContext()))
        {
            writer.Stores.AddRange(
                new Store
                {
                    OrganizationId = organizationId,
                    Name = "Visible",
                    Code = "VISIBLE"
                },
                new Store
                {
                    OrganizationId = Guid.NewGuid(),
                    Name = "Hidden",
                    Code = "HIDDEN"
                });
            await writer.SaveChangesAsync();
        }

        await using var reader = new BayCheckDbContext(options, context);
        var stores = await reader.Stores.ToListAsync();

        Assert.Single(stores);
        Assert.Equal("Visible", stores[0].Name);
    }

    private sealed class TestOrganizationContext(
        Guid organizationId,
        string actorId,
        IReadOnlyList<string> roles) : IOrganizationContext
    {
        public Guid OrganizationId { get; } = organizationId;
        public string ActorUserId { get; } = actorId;
        public string Email => "manager@example.com";
        public string DisplayName => "Manager";
        public IReadOnlyList<string> EntraRoles { get; } = roles;
    }

    private sealed class BypassOrganizationContext : IOrganizationContext
    {
        public Guid OrganizationId => Guid.Empty;
        public string ActorUserId => "seed";
        public string Email => "seed@example.com";
        public string DisplayName => "Seed";
        public IReadOnlyList<string> EntraRoles => [];
    }
}
