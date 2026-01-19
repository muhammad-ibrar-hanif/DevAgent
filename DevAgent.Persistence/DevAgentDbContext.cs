using DevAgent.Models;
using Microsoft.EntityFrameworkCore;
using System.Reflection.Emit;

namespace DevAgent.Persistence
{
    public class DevAgentDbContext : DbContext
    {
        public DbSet<AgentState> AgentStates { get; set; }

        public DevAgentDbContext(DbContextOptions<DevAgentDbContext> options) : base(options)
        {
        }

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            modelBuilder.Entity<AgentState>().ToTable("AgentStates");
        }
    }
}
