using Microsoft.AspNetCore.DataProtection.EntityFrameworkCore;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace OrnamentKeeper.Api.Data;

public class AppDbContext(DbContextOptions<AppDbContext> options)
    : IdentityUserContext<AppUser, Guid>(options),
        IDataProtectionKeyContext
{
    public DbSet<Collection> Collections => Set<Collection>();
    public DbSet<Series> Series => Set<Series>();
    public DbSet<Ornament> Ornaments => Set<Ornament>();
    public DbSet<BackupRun> BackupRuns => Set<BackupRun>();

    /// <summary>Keys that protect sign-in cookies. Stored so that updates do not sign everyone out.</summary>
    public DbSet<DataProtectionKey> DataProtectionKeys => Set<DataProtectionKey>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        builder
            .Entity<AppUser>()
            .HasOne(user => user.Collection)
            .WithMany()
            .HasForeignKey(user => user.CollectionId)
            .OnDelete(DeleteBehavior.Restrict);

        builder.Entity<AppUser>().Property(user => user.PasswordLinkHash).HasMaxLength(64);
        builder.Entity<AppUser>().HasIndex(user => user.PasswordLinkHash).IsUnique();

        builder.Entity<BackupRun>().HasIndex(run => run.RequestedAt);

        builder.Entity<Series>(series =>
        {
            series.HasOne<Collection>().WithMany().HasForeignKey(s => s.CollectionId);
            series.Property(s => s.Name).HasMaxLength(Data.Series.NameMaxLength);
            series.Property(s => s.NormalizedName).HasMaxLength(Data.Series.NameMaxLength);
            series.HasIndex(s => new { s.CollectionId, s.NormalizedName }).IsUnique();
        });

        builder.Entity<Ornament>(ornament =>
        {
            ornament.HasOne<Collection>().WithMany().HasForeignKey(o => o.CollectionId);
            ornament.Property(o => o.Name).HasMaxLength(Ornament.NameMaxLength);
            ornament.Property(o => o.EditionName).HasMaxLength(Ornament.EditionNameMaxLength);
            ornament.Property(o => o.ItemNumber).HasMaxLength(Ornament.ItemNumberMaxLength);
            ornament.Property(o => o.Owner).HasMaxLength(Ornament.OwnerMaxLength);
            ornament.Property(o => o.Price).HasPrecision(10, 2);
            ornament.Property(o => o.Notes).HasMaxLength(Ornament.NotesMaxLength);

            // Including the collection makes the database refuse a series from someone else's.
            ornament
                .HasOne(o => o.Series)
                .WithMany(s => s.Ornaments)
                .HasForeignKey(o => new { o.SeriesId, o.CollectionId })
                .HasPrincipalKey(s => new { s.Id, s.CollectionId })
                .OnDelete(DeleteBehavior.NoAction);
        });
    }
}
