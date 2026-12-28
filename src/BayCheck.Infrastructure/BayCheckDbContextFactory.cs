using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace BayCheck.Infrastructure;

public sealed class BayCheckDbContextFactory : IDesignTimeDbContextFactory<BayCheckDbContext>
{
    public BayCheckDbContext CreateDbContext(string[] args)
    {
        var optionsBuilder = new DbContextOptionsBuilder<BayCheckDbContext>();
        var connectionString =
            Environment.GetEnvironmentVariable("ConnectionStrings__DefaultConnection")
            ?? "Server=tcp:placeholder.database.windows.net,1433;Initial Catalog=BayCheckDb;User ID=placeholder;Password=placeholder;Encrypt=True;TrustServerCertificate=False;";

        optionsBuilder.UseSqlServer(connectionString);

        return new BayCheckDbContext(optionsBuilder.Options, new DesignTimeOrganizationContext());
    }

    private sealed class DesignTimeOrganizationContext : IOrganizationContext
    {
        public Guid OrganizationId => Guid.Empty;
        public string? ActorUserId => null;
        public string? Email => null;
        public string DisplayName => "Migration";
        public IReadOnlyList<string> EntraRoles => [];
    }
}
