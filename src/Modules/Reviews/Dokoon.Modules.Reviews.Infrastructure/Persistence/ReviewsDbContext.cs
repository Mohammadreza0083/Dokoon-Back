using Dokoon.BuildingBlocks.Infrastructure.Persistence;
using Dokoon.Modules.Reviews.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Dokoon.Modules.Reviews.Infrastructure.Persistence;

public sealed class ReviewsDbContext(DbContextOptions<ReviewsDbContext> options) : ModuleDbContext(options, SchemaName)
{
    public const string SchemaName = "reviews";

    public DbSet<FoodReview> FoodReviews => Set<FoodReview>();
    public DbSet<FoodReviewStats> FoodReviewStats => Set<FoodReviewStats>();
    public DbSet<ModerationSettings> Settings => Set<ModerationSettings>();
    public DbSet<ModerationDecision> Decisions => Set<ModerationDecision>();
    public DbSet<BannedTerm> BannedTerms => Set<BannedTerm>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<FoodReview>(b =>
        {
            b.ToTable("food_reviews");
            b.HasIndex(x => new { x.UserId, x.FoodId }).IsUnique();
            b.HasIndex(x => new { x.FoodId, x.Status, x.CreatedAt, x.Id }).IsDescending(false, false, true, true);
            b.Property(x => x.Status).HasConversion<string>();
        });

        modelBuilder.Entity<FoodReviewStats>(b =>
        {
            b.ToTable("food_review_stats");
            b.HasKey(x => x.FoodId);
        });

        modelBuilder.Entity<BannedTerm>(b =>
        {
            b.ToTable("banned_terms");
            b.HasKey(x => x.Term);
        });
    }

    public static ReviewsDbContext Create(string connectionString)
        => new(new DbContextOptionsBuilder<ReviewsDbContext>()
            .UseDokoonPostgres(connectionString, SchemaName, typeof(ReviewsDbContext).Assembly)
            .Options);
}

internal sealed class ReviewsDesignTimeFactory : IDesignTimeDbContextFactory<ReviewsDbContext>
{
    public ReviewsDbContext CreateDbContext(string[] args)
        => ReviewsDbContext.Create(Environment.GetEnvironmentVariable("Database__MigrationConnectionString")
            ?? "Host=localhost;Database=dokoon_design_time");
}
