using BayCheck.Api.Controllers;
using BayCheck.Core.Entities;
using BayCheck.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace BayCheck.Tests;

public class CorrectiveActionOrderingTests
{
    [Fact]
    public void SeverityOrderingUsesPriorityRatherThanStoredTextOrder()
    {
        var options = new DbContextOptionsBuilder<BayCheckDbContext>()
            .UseSqlServer("Server=(localdb)\\MSSQLLocalDB;Database=BayCheckOrderingTests;Trusted_Connection=True;")
            .Options;
        using var db = new BayCheckDbContext(options, new TestOrganizationContext());

        var sql = CorrectiveActionOrdering
            .BySeverityDescending(db.CorrectiveActions)
            .ToQueryString();

        Assert.Contains("ORDER BY CASE", sql, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("High", sql);
        Assert.Contains("Medium", sql);
    }

    private sealed class TestOrganizationContext : IOrganizationContext
    {
        public Guid OrganizationId { get; } = Guid.NewGuid();
        public string ActorUserId => "actor";
        public string Email => "actor@example.com";
        public string DisplayName => "Actor";
        public IReadOnlyList<string> EntraRoles => [];
    }
}
