using Dokoon.BuildingBlocks.Infrastructure.Persistence;
using Dokoon.Modules.Notifications.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Dokoon.Modules.Notifications.Infrastructure.Persistence;

public sealed class NotificationsDbContext(DbContextOptions<NotificationsDbContext> options) : ModuleDbContext(options, SchemaName)
{
    public const string SchemaName = "notifications";

    public DbSet<Notification> Notifications => Set<Notification>();
    public DbSet<Delivery> Deliveries => Set<Delivery>();
    public DbSet<PushSubscription> PushSubscriptions => Set<PushSubscription>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<Notification>(b =>
        {
            b.ToTable("notifications");
            b.HasIndex(x => new { x.Audience, x.RecipientId, x.CreatedAt, x.Id }).IsDescending(false, false, true, true);
            b.HasIndex(x => new { x.SourceEventId, x.Kind }).IsUnique();
        });

        modelBuilder.Entity<Delivery>(b =>
        {
            b.ToTable("deliveries");
            b.HasKey(x => new { x.NotificationId, x.Channel, x.TargetHash });
            b.HasOne<Notification>().WithMany().HasForeignKey(x => x.NotificationId);
        });

        modelBuilder.Entity<PushSubscription>(b =>
        {
            b.ToTable("push_subscriptions");
            b.HasIndex(x => new { x.RestaurantId, x.TokenHash }).IsUnique();
        });
    }

    public static NotificationsDbContext Create(string connectionString)
        => new(new DbContextOptionsBuilder<NotificationsDbContext>()
            .UseDokoonPostgres(connectionString, SchemaName, typeof(NotificationsDbContext).Assembly)
            .Options);
}

internal sealed class NotificationsDesignTimeFactory : IDesignTimeDbContextFactory<NotificationsDbContext>
{
    public NotificationsDbContext CreateDbContext(string[] args)
        => NotificationsDbContext.Create(Environment.GetEnvironmentVariable("Database__MigrationConnectionString")
            ?? "Host=localhost;Database=dokoon_design_time");
}
