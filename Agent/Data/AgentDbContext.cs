using Microsoft.EntityFrameworkCore;
using System;

namespace Zepwire.Agent.Data;

public class AgentDbContext : DbContext
{
    public DbSet<CachedTask> CachedTasks { get; set; } = null!;

    public AgentDbContext(DbContextOptions<AgentDbContext> options)
        : base(options)
    {
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<CachedTask>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Payload).IsRequired();
        });
    }
}

public class CachedTask
{
    public string Id { get; set; } = Guid.NewGuid().ToString();
    public string TaskType { get; set; } = string.Empty;
    public string Payload { get; set; } = string.Empty;
    public DateTime ScheduledTime { get; set; } = DateTime.UtcNow;
    public bool IsExecuted { get; set; }
}
