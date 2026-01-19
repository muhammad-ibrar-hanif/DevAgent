using Microsoft.EntityFrameworkCore;

namespace DevAgent.Memory;

/// <summary>
/// Entity Framework Core DbContext for SQL Server-based memory persistence.
/// Uses local SQL Server Express database (append-only, thread-safe).
/// </summary>
public class MemoryDbContext : DbContext
{
    private static readonly string _connectionString = 
        @"Server=.\SQLEXPRESS;Database=DevAgentMemory;Trusted_Connection=True;TrustServerCertificate=True;";

    /// <summary>
    /// Gets or sets the BusinessDomainMemory table.
    /// </summary>
    public DbSet<BusinessDomainMemory> BusinessDomainMemory { get; set; }

    /// <summary>
    /// Gets or sets the ApplicationFlowMemory table.
    /// </summary>
    public DbSet<ApplicationFlowMemory> ApplicationFlowMemory { get; set; }

    /// <summary>
    /// Gets or sets the DecisionMemory table.
    /// </summary>
    public DbSet<DecisionMemory> DecisionMemory { get; set; }

    /// <summary>
    /// Gets or sets the FailureMemory table.
    /// </summary>
    public DbSet<FailureMemory> FailureMemory { get; set; }

    /// <summary>
    /// Gets or sets the AgentState table.
    /// </summary>
    public DbSet<AgentState> AgentStates { get; set; }

    /// <summary>
    /// Gets the SQL Server connection string.
    /// </summary>
    public static string ConnectionString => _connectionString;

    /// <summary>
    /// Initializes a new instance of MemoryDbContext with options.
    /// </summary>
    public MemoryDbContext(DbContextOptions<MemoryDbContext> options) : base(options)
    {
    }

    /// <summary>
    /// Configures the database model and SQL Server connection.
    /// </summary>
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        // Configure MemoryEntry base class and derived types
        modelBuilder.Entity<MemoryEntry>()
            .HasKey(m => m.Id)
            .HasName("PK_MemoryEntry_Id");

        modelBuilder.Entity<MemoryEntry>()
            .Property(m => m.Id)
            .HasMaxLength(36) // GUID string length
            .IsRequired();

        modelBuilder.Entity<MemoryEntry>()
            .Property(m => m.Type)
            .IsRequired();

        modelBuilder.Entity<MemoryEntry>()
            .Property(m => m.Content)
            .HasColumnType("NVARCHAR(MAX)")
            .IsRequired();

        modelBuilder.Entity<MemoryEntry>()
            .Property(m => m.Reason)
            .HasColumnType("NVARCHAR(MAX)")
            .IsRequired();

        modelBuilder.Entity<MemoryEntry>()
            .Property(m => m.ReferenceId)
            .HasMaxLength(36)
            .IsRequired(false);

        modelBuilder.Entity<MemoryEntry>()
            .Property(m => m.EmbeddingBytes)
            .HasColumnType("VARBINARY(MAX)")
            .IsRequired(false);

        modelBuilder.Entity<MemoryEntry>()
            .Property(m => m.EmbeddingDimensions)
            .HasDefaultValue(384);

        modelBuilder.Entity<MemoryEntry>()
            .Property(m => m.CreatedAt)
            .HasDefaultValueSql("GETUTCDATE()");

        // Table per type inheritance
        modelBuilder.Entity<BusinessDomainMemory>().ToTable("BusinessDomainMemory");
        modelBuilder.Entity<ApplicationFlowMemory>().ToTable("ApplicationFlowMemory");
        modelBuilder.Entity<DecisionMemory>().ToTable("DecisionMemory");
        modelBuilder.Entity<FailureMemory>().ToTable("FailureMemory");

        modelBuilder.Entity<FailureMemory>()
            .Property(f => f.StackTrace)
            .HasColumnType("NVARCHAR(MAX)")
            .IsRequired(false);

        modelBuilder.Entity<FailureMemory>()
            .Property(f => f.Resolution)
            .HasColumnType("NVARCHAR(MAX)")
            .IsRequired(false);

        // Configure AgentState
        modelBuilder.Entity<AgentState>()
            .HasKey(a => a.Id)
            .HasName("PK_AgentState_Id");

        modelBuilder.Entity<AgentState>()
            .Property(a => a.Id)
            .HasMaxLength(36)
            .IsRequired();

        modelBuilder.Entity<AgentState>()
            .Property(a => a.TaskId)
            .HasMaxLength(256)
            .IsRequired();

        modelBuilder.Entity<AgentState>()
            .Property(a => a.Status)
            .HasMaxLength(50)
            .IsRequired();

        modelBuilder.Entity<AgentState>()
            .Property(a => a.Context)
            .HasColumnType("NVARCHAR(MAX)")
            .IsRequired(false);

        modelBuilder.Entity<AgentState>()
            .Property(a => a.CreatedAt)
            .HasDefaultValueSql("GETUTCDATE()");

        // Create indices for common queries
        modelBuilder.Entity<MemoryEntry>()
            .HasIndex(m => m.CreatedAt)
            .HasDatabaseName("IX_MemoryEntry_CreatedAt");

        modelBuilder.Entity<MemoryEntry>()
            .HasIndex(m => m.Type)
            .HasDatabaseName("IX_MemoryEntry_Type");

        modelBuilder.Entity<MemoryEntry>()
            .HasIndex(m => m.ReferenceId)
            .HasDatabaseName("IX_MemoryEntry_ReferenceId");

        modelBuilder.Entity<AgentState>()
            .HasIndex(a => a.TaskId)
            .HasDatabaseName("IX_AgentState_TaskId");
    }

    /// <summary>
    /// Configures the SQL Server connection string.
    /// </summary>
    protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder)
    {
        if (!optionsBuilder.IsConfigured)
        {
            optionsBuilder.UseSqlServer(_connectionString);
        }
    }
}
