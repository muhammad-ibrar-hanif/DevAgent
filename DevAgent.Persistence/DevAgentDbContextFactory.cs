using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace DevAgent.Persistence
{
    public class DevAgentDbContextFactory : IDesignTimeDbContextFactory<DevAgentDbContext>
    {
        public DevAgentDbContext CreateDbContext(string[] args)
        {
            var optionsBuilder = new DbContextOptionsBuilder<DevAgentDbContext>();

            // TODO: Replace with your SQL Express connection string
            var connectionString = @"Server=.\SQLEXPRESS;Database=DevAgentDB;Trusted_Connection=True;";

            optionsBuilder.UseSqlServer(connectionString);

            return new DevAgentDbContext(optionsBuilder.Options);
        }
    }
}
