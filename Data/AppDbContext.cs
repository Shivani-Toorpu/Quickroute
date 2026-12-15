using Microsoft.EntityFrameworkCore;
using QuickRoute.Models;

namespace QuickRoute.Data;

public class AppDbContext : DbContext
{
    public AppDbContext(DbContextOptions<AppDbContext> options) : base(options) { }

    public DbSet<ShortUrl> ShortUrls { get; set; }
    public DbSet<DailyClicks> DailyClicks => Set<DailyClicks>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<ShortUrl>(entity =>
        {
            entity.HasKey(e => e.Id);
            entity.HasIndex(e => e.ShortCode).IsUnique();
            entity.HasIndex(e => e.Alias).IsUnique();
            entity.Property(e => e.Alias).HasMaxLength(30);
            entity.Property(e => e.OriginalUrl).IsRequired();
            entity.Property(e => e.ShortCode).IsRequired();
        });
        modelBuilder.Entity<DailyClicks>(entity =>
        {
            entity.HasKey(e => new { e.LinkId, e.Day });
            entity.HasOne<ShortUrl>().WithMany().HasForeignKey(e => e.LinkId);
        });
    }
}
