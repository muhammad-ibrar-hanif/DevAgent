using Microsoft.EntityFrameworkCore;

namespace DevAgent.Orchestrator;

/// <summary>
/// Entity Framework Core DbContext for SQL Server-based orchestrator persistence.
/// Manages AgentTask and TaskHistory tables for task state recovery and audit trails.
/// </summary>
public class OrchestratorDbContext : DbContext
{
    private static readonly string _connectionString =
        @"Server=.\SQLEXPRESS;Database=DevAgentOrchestrator;Trusted_Connection=True;TrustServerCertificate=True;";

    /// <summary>
    /// Gets or sets the AgentTasks table.
    /// </summary>
    public DbSet<AgentTask> AgentTasks { get; set; }

    /// <summary>
    /// Gets or sets the TaskHistory table.
    /// </summary>
    public DbSet<TaskHistory> TaskHistories { get; set; }

    /// <summary>
    /// Gets the SQL Server connection string.
    /// </summary>
    public static string ConnectionString => _connectionString;

    /// <summary>
    /// Initializes a new instance of OrchestratorDbContext with options.
    /// </summary>
    public OrchestratorDbContext(DbContextOptions<OrchestratorDbContext> options) : base(options)
    {
    }

    /// <summary>
    /// Configures the database model and SQL Server connection.
    /// </summary>
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        // Configure AgentTask entity
        modelBuilder.Entity<AgentTask>(entity =>
        {
            entity.HasKey(t => t.TaskId);

            entity.Property(t => t.TaskId)
                .HasColumnType("NVARCHAR(36)")
                .IsRequired();

            entity.Property(t => t.AgentType)
                .HasConversion<int>()
                .IsRequired();

            entity.Property(t => t.Status)
                .HasConversion<int>()
                .IsRequired();

            entity.Property(t => t.Input)
                .HasColumnType("NVARCHAR(MAX)")
                .IsRequired();

            entity.Property(t => t.Output)
                .HasColumnType("NVARCHAR(MAX)");

            entity.Property(t => t.CreatedAt)
                .HasColumnType("DATETIME2")
                .HasDefaultValueSql("GETUTCDATE()")
                .IsRequired();

            entity.Property(t => t.StartedAt)
                .HasColumnType("DATETIME2");

            entity.Property(t => t.CompletedAt)
                .HasColumnType("DATETIME2");

            entity.Property(t => t.ErrorMessage)
                .HasColumnType("NVARCHAR(MAX)");

            entity.Property(t => t.ErrorStackTrace)
                .HasColumnType("NVARCHAR(MAX)");

            entity.Property(t => t.ParentTaskId)
                .HasColumnType("NVARCHAR(36)");

            entity.Property(t => t.Deadline)
                .HasColumnType("DATETIME2");

            entity.Property(t => t.RetryCount)
                .HasDefaultValue(0)
                .IsRequired();

            entity.Property(t => t.MaxRetries)
                .HasDefaultValue(3)
                .IsRequired();

            // Create indices for efficient querying
            entity.HasIndex(t => t.Status)
                .HasDatabaseName("IX_AgentTask_Status");

            entity.HasIndex(t => t.AgentType)
                .HasDatabaseName("IX_AgentTask_AgentType");

            entity.HasIndex(t => t.CreatedAt)
                .HasDatabaseName("IX_AgentTask_CreatedAt");

            entity.HasIndex(t => t.ParentTaskId)
                .HasDatabaseName("IX_AgentTask_ParentTaskId");

            entity.HasIndex(t => new { t.Status, t.CreatedAt })
                .HasDatabaseName("IX_AgentTask_Status_CreatedAt");
        });

        // Configure TaskHistory entity
        modelBuilder.Entity<TaskHistory>(entity =>
        {
            entity.HasKey(h => h.HistoryId);

            entity.Property(h => h.HistoryId)
                .ValueGeneratedOnAdd()
                .IsRequired();

            entity.Property(h => h.TaskId)
                .HasColumnType("NVARCHAR(36)")
                .IsRequired();

            entity.Property(h => h.ActionTaken)
                .HasColumnType("NVARCHAR(256)")
                .IsRequired();

            entity.Property(h => h.Details)
                .HasColumnType("NVARCHAR(MAX)");

            entity.Property(h => h.Reason)
                .HasColumnType("NVARCHAR(MAX)")
                .IsRequired();

            entity.Property(h => h.Timestamp)
                .HasColumnType("DATETIME2")
                .HasDefaultValueSql("GETUTCDATE()")
                .IsRequired();

            entity.Property(h => h.StatusAfterAction)
                .HasConversion<int>()
                .IsRequired();

            // Create indices for efficient querying
            entity.HasIndex(h => h.TaskId)
                .HasDatabaseName("IX_TaskHistory_TaskId");

            entity.HasIndex(h => h.Timestamp)
                .HasDatabaseName("IX_TaskHistory_Timestamp");

            entity.HasIndex(h => new { h.TaskId, h.Timestamp })
                .HasDatabaseName("IX_TaskHistory_TaskId_Timestamp");

            // Optional: Foreign key constraint (if you want to enforce referential integrity)
            entity.HasOne<AgentTask>()
                .WithMany()
                .HasForeignKey(h => h.TaskId)
                .OnDelete(DeleteBehavior.Cascade)
                .IsRequired(false);
        });

        // Configure default database values
        foreach (var entity in modelBuilder.Model.GetEntityTypes())
        {
            var dateTimeProperties = entity.FindProperties(p =>
                p.ClrType == typeof(DateTime) || p.ClrType == typeof(DateTime?));

            foreach (var property in dateTimeProperties)
            {
                if (property.GetColumnName()?.EndsWith("At") == true && property.ValueGenerated == Microsoft.EntityFrameworkCore.Metadata.ValueGenerated.Never)
                {
                    property.SetColumnType("DATETIME2");
                }
            }
        }
    }

    /// <summary>
    /// Configures the database connection for this context.
    /// Uses SQL Server Express with the predefined connection string.
    /// </summary>
    protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder)
    {
        if (!optionsBuilder.IsConfigured)
        {
            optionsBuilder.UseSqlServer(_connectionString, options =>
            {
                options.EnableRetryOnFailure(maxRetryCount: 3, maxRetryDelaySeconds: 5, errorNumbersToAdd: null);
                options.CommandTimeout(30);
            });
        }

        base.OnConfiguring(optionsBuilder);
    }
}
