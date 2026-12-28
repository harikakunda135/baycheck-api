using Microsoft.EntityFrameworkCore;
using BayCheck.Core.Entities;
using BayCheck.Infrastructure;

namespace BayCheck.Tests;

public class AuditEventTests
{
    [Fact]
    public void AuditEventsCannotBeModified()
    {
        var options = new DbContextOptionsBuilder<BayCheckDbContext>()
            .UseSqlServer("Server=tcp:placeholder.database.windows.net,1433;Initial Catalog=BayCheckDb;User ID=placeholder;Password=placeholder;Encrypt=True;TrustServerCertificate=False;")
            .Options;
        using var db = new BayCheckDbContext(options, new TestOrganizationContext());
        var audit = new AuditEvent
        {
            Id = 1,
            OrganizationId = Guid.NewGuid(),
            EntityType = "Inspection",
            EntityId = Guid.NewGuid().ToString(),
            Action = "Created",
            ActorUserId = "test"
        };

        db.AuditEvents.Attach(audit);
        audit.Action = "Changed";
        db.Entry(audit).State = EntityState.Modified;

        Assert.Throws<InvalidOperationException>(() => db.SaveChanges());
    }

    private sealed class TestOrganizationContext : IOrganizationContext
    {
        public Guid OrganizationId { get; } = Guid.Parse("11111111-1111-1111-1111-111111111111");
        public string ActorUserId => "test";
        public string Email => "test@example.com";
        public string DisplayName => "Test user";
        public IReadOnlyList<string> EntraRoles => [];
    }
}
