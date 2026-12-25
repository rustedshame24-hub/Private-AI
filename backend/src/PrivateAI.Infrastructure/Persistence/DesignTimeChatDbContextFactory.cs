using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using PrivateAI.SharedKernel.Identity;

namespace PrivateAI.Infrastructure.Persistence;

/// <summary>
/// Lets <c>dotnet ef migrations add</c> build the model from this project alone, without starting
/// the API or knowing any password. It never connects to a database.
/// </summary>
public sealed class DesignTimeChatDbContextFactory : IDesignTimeDbContextFactory<ChatDbContext>
{
    public ChatDbContext CreateDbContext(string[] args) =>
        new(new DbContextOptionsBuilder<ChatDbContext>()
            .UseNpgsql("Host=localhost;Database=design_time_only")
            .Options,
            new NoUser());

    /// <summary>The model has filters by user, but nothing is ever queried here.</summary>
    private sealed class NoUser : ICurrentUser
    {
        public UserId UserId => throw new NotSupportedException();

        public TenantId TenantId => throw new NotSupportedException();
    }
}
