using Idempotency.Data.Entities;
using Microsoft.EntityFrameworkCore;

namespace Idempotency.Data;

public class AppDbContext : DbContext
{
    public DbSet<IdempotentRequest> IdempotentRequests => Set<IdempotentRequest>();

    public AppDbContext(DbContextOptions<AppDbContext> options) : base(options) { }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        var e = modelBuilder.Entity<IdempotentRequest>();

        e.HasIndex(x => x.Key).IsUnique();
        e.Property(x => x.Key).HasMaxLength(120).IsRequired();
        e.Property(x => x.Method).HasMaxLength(10).IsRequired();
        e.Property(x => x.Path).HasMaxLength(512).IsRequired();
        e.Property(x => x.RequestHash).HasMaxLength(256);
        e.Property(x => x.ContentType).HasMaxLength(256);
    }
}
