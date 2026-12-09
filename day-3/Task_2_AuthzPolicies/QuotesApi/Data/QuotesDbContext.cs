using Microsoft.EntityFrameworkCore;
using QuotesApi.Domain.Collections;
using QuotesApi.Models;

namespace QuotesApi.Data;

public class QuotesDbContext(DbContextOptions<QuotesDbContext> options) : DbContext(options)
{
    public DbSet<Quote> Quotes => Set<Quote>();
    public DbSet<Collection> Collections => Set<Collection>();
    public DbSet<User> Users => Set<User>();
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<Quote>(entity =>
        {
            entity.ToTable("Quotes");
            entity.HasKey(q => q.Id);

            entity.Property(q => q.Author)
                .IsRequired()
                .HasMaxLength(Quote.AuthorMaxLength);

            entity.Property(q => q.Text)
                .IsRequired()
                .HasMaxLength(Quote.TextMaxLength);

            entity.Property(q => q.CreatedAt)
                .IsRequired();

            entity.Property(q => q.IsDeleted)
                .IsRequired()
                .HasDefaultValue(false);

            entity.Property(q => q.OwnerId).HasMaxLength(512);

            // Soft delete: deleted quotes are invisible to every query.
            entity.HasQueryFilter(q => !q.IsDeleted);

            entity.HasIndex(q => q.CreatedAt);
        });

        modelBuilder.Entity<User>(entity =>
        {
            entity.ToTable("Users");
            entity.HasKey(u => u.Id);
            entity.Property(u => u.Email).IsRequired().HasMaxLength(User.EmailMaxLength);
            entity.HasIndex(u => u.Email).IsUnique();
            entity.Property(u => u.PasswordHash).IsRequired();
            entity.Property(u => u.Scopes).IsRequired().HasMaxLength(512).HasDefaultValue(string.Empty);
        });

        modelBuilder.Entity<RefreshToken>(entity =>
        {
            entity.ToTable("RefreshTokens");
            entity.HasKey(t => t.Id);
            entity.Property(t => t.Token).IsRequired().HasMaxLength(64);
            entity.HasIndex(t => t.Token).IsUnique();
            entity.Property(t => t.ReplacedByToken).HasMaxLength(64);
            entity.HasIndex(t => t.FamilyId);
            entity.HasOne<User>().WithMany().HasForeignKey(t => t.UserId);
        });

        modelBuilder.Entity<Collection>(entity =>
        {
            entity.ToTable("Collections");
            entity.HasKey(c => c.Id);
            entity.Property(c => c.Id).ValueGeneratedNever();

            entity.Property(c => c.Name)
                .IsRequired()
                .HasMaxLength(Collection.NameMaxStorageLength);

            entity.Property(c => c.OwnerId)
                .IsRequired()
                .HasMaxLength(Collection.OwnerIdMaxLength);

            entity.HasIndex(c => c.OwnerId);

            // Optimistic concurrency: UPDATE ... WHERE Id = @id AND Version = @loadedVersion.
            // Every aggregate change bumps Version, so item-only changes still touch the root row.
            entity.Property(c => c.Version).IsConcurrencyToken();

            // CollectionItem is a value object: owned by Collection, stored in its own table,
            // with no identity outside its collection. No FK to Quotes: aggregates reference
            // each other by id only, so deleting a quote never mutates a collection behind its back.
            entity.OwnsMany(c => c.Items, items =>
            {
                items.ToTable("CollectionItems");
                items.WithOwner().HasForeignKey("CollectionId");

                // Composite key doubles as a DB-level guard against duplicate quotes.
                items.HasKey("CollectionId", nameof(CollectionItem.QuoteId));
                items.Property(i => i.QuoteId).ValueGeneratedNever();
                // SQLite stores DateTime as text without a Kind; mark values read back as UTC
                // so they serialize with a 'Z' exactly like freshly added ones.
                items.Property(i => i.AddedAt)
                    .IsRequired()
                    .HasConversion(
                        v => v,
                        v => DateTime.SpecifyKind(v, DateTimeKind.Utc));
            });

            entity.Navigation(c => c.Items).UsePropertyAccessMode(PropertyAccessMode.Field);
        });
    }
}
