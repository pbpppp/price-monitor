using Microsoft.EntityFrameworkCore;
using PriceMonitor.Models;

namespace PriceMonitor.Data;

public class AppDbContext : DbContext
{
    public AppDbContext(DbContextOptions<AppDbContext> options) : base(options)
    {
    }

    public DbSet<Store> Stores => Set<Store>();
    public DbSet<Product> Products => Set<Product>();
    public DbSet<ProductLink> ProductLinks => Set<ProductLink>();
    public DbSet<PriceRecord> PriceRecords => Set<PriceRecord>();
    public DbSet<CollectionRun> CollectionRuns => Set<CollectionRun>();
    public DbSet<CollectionLogEntry> CollectionLogEntries => Set<CollectionLogEntry>();
    public DbSet<ScheduleSettings> ScheduleSettings => Set<ScheduleSettings>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Store>()
            .HasIndex(s => s.Code)
            .IsUnique();

        modelBuilder.Entity<ProductLink>()
            .HasIndex(l => new { l.ProductId, l.StoreId })
            .IsUnique();

        modelBuilder.Entity<ProductLink>()
            .HasOne(l => l.Product)
            .WithMany(p => p.Links)
            .HasForeignKey(l => l.ProductId)
            .OnDelete(DeleteBehavior.Cascade);

        modelBuilder.Entity<ProductLink>()
            .HasOne(l => l.Store)
            .WithMany(s => s.ProductLinks)
            .HasForeignKey(l => l.StoreId)
            .OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<PriceRecord>()
            .HasOne(r => r.Product)
            .WithMany(p => p.PriceRecords)
            .HasForeignKey(r => r.ProductId)
            .OnDelete(DeleteBehavior.Cascade);

        modelBuilder.Entity<PriceRecord>()
            .HasOne(r => r.Store)
            .WithMany()
            .HasForeignKey(r => r.StoreId)
            .OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<PriceRecord>()
            .HasOne(r => r.CollectionRun)
            .WithMany(run => run.PriceRecords)
            .HasForeignKey(r => r.CollectionRunId)
            .OnDelete(DeleteBehavior.Cascade);

        modelBuilder.Entity<CollectionLogEntry>()
            .HasOne(e => e.CollectionRun)
            .WithMany(run => run.Entries)
            .HasForeignKey(e => e.CollectionRunId)
            .OnDelete(DeleteBehavior.Cascade);

        modelBuilder.Entity<CollectionLogEntry>()
            .HasOne(e => e.Product)
            .WithMany()
            .HasForeignKey(e => e.ProductId)
            .OnDelete(DeleteBehavior.SetNull);

        modelBuilder.Entity<CollectionLogEntry>()
            .HasOne(e => e.Store)
            .WithMany()
            .HasForeignKey(e => e.StoreId)
            .OnDelete(DeleteBehavior.SetNull);
    }
}
