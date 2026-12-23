using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace IMS.Infrastructure.Persistence
{
    /// <summary>Used only by "dotnet ef", so creating a migration needs neither secrets nor a running database.</summary>
    public class ApplicationDbContextFactory : IDesignTimeDbContextFactory<ApplicationDbContext>
    {
        public ApplicationDbContext CreateDbContext(string[] args)
        {
            var connectionString = Environment.GetEnvironmentVariable("ConnectionStrings__DefaultConnection");
            if (string.IsNullOrWhiteSpace(connectionString))
                connectionString = "Host=localhost;Database=ims";
            return new(new DbContextOptionsBuilder<ApplicationDbContext>().UseNpgsql(connectionString).Options);
        }
    }
}
