using System.Text.Json;
using Dokoon.BuildingBlocks.Application.Paging;
using Dokoon.BuildingBlocks.Infrastructure.Outbox;
using Dokoon.BuildingBlocks.Infrastructure.Persistence;
using Dokoon.Modules.Notifications.Contracts;
using Dokoon.Modules.Support.Application;
using Dokoon.Modules.Support.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Dokoon.Modules.Support.Infrastructure;

public sealed class SupportDbContext(DbContextOptions<SupportDbContext> options) : ModuleDbContext(options, SchemaName)
{
    public const string SchemaName = "support";
    public DbSet<SupportRevision> Revisions => Set<SupportRevision>();
    public DbSet<Ticket> Tickets => Set<Ticket>();
    public DbSet<PartnerRequest> Applications => Set<PartnerRequest>();
    public DbSet<CourierConsent> Consents => Set<CourierConsent>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.Entity<Ticket>().Ignore(x => x.PublicMessages);
        modelBuilder.Entity<Ticket>().HasIndex(x => new { x.CityId, x.IsArchived, x.ActiveOrder });
        modelBuilder.Entity<Ticket>().HasIndex(x => new { x.Role, x.OwnerId, x.Id });
        modelBuilder.Entity<Ticket>().HasMany(x => x.Messages).WithOne().HasForeignKey(x => x.TicketId);
        modelBuilder.Entity<TicketMessage>().Property(x => x.Id).ValueGeneratedNever();
        modelBuilder.Entity<PartnerRequest>().HasIndex(x => new { x.Phone, x.CreatedAt });
        modelBuilder.Entity<CourierConsent>().HasKey(x => x.CourierId);
    }

    public static SupportDbContext Create(string connectionString)
        => new(new DbContextOptionsBuilder<SupportDbContext>()
            .UseDokoonPostgres(connectionString, SchemaName, typeof(SupportDbContext).Assembly).Options);
}

internal sealed class SupportFactory : IDesignTimeDbContextFactory<SupportDbContext>
{
    public SupportDbContext CreateDbContext(string[] args) => SupportDbContext.Create(
        Environment.GetEnvironmentVariable("Database__MigrationConnectionString") ?? "Host=localhost;Database=dokoon_design_time");
}

public sealed class SupportStore(SupportDbContext db) : ISupportStore
{
    private IQueryable<Ticket> Owned(Owner owner) => db.Tickets.Where(t => t.OwnerId == owner.UserId && t.Role == owner.Role);

    public Task<Ticket?> FindAsync(Owner owner, Guid id, CancellationToken ct)
        => Owned(owner).Include(x => x.Messages).SingleOrDefaultAsync(x => x.Id == id, ct);

    public Task<List<TicketActivity>> ListAsync(Owner owner, CursorPosition? before, CancellationToken ct)
    {
        var rows = Owned(owner).AsNoTracking().Select(t => new
        {
            Ticket = t,
            UpdatedAt = t.Messages.Where(m => m.Author != "note").Max(m => (DateTimeOffset?)m.CreatedAt) ?? t.CreatedAt,
        });
        if (before is { } cursor)
        {
            rows = rows.Where(x => x.UpdatedAt < cursor.SortKey
                || (x.UpdatedAt == cursor.SortKey && x.Ticket.Id.CompareTo(cursor.Id) < 0));
        }

        return rows.OrderByDescending(x => x.UpdatedAt).ThenByDescending(x => x.Ticket.Id)
            .Take(21).Select(x => new TicketActivity(x.Ticket, x.UpdatedAt)).ToListAsync(ct);
    }

    public async Task SaveAsync(Ticket ticket, bool create, CancellationToken ct)
    {
        if (create) db.Tickets.Add(ticket);
        foreach (var entry in db.ChangeTracker.Entries<TicketMessage>().Where(x => x.State == EntityState.Added && x.Entity.Author == "support").ToArray())
        {
            var message = entry.Entity;
            var reply = new TicketAnswered(message.Id, message.CreatedAt, ticket.Id, ticket.OwnerId, ticket.Role);
            db.Set<OutboxMessage>().Add(new OutboxMessage
            {
                Id = reply.EventId,
                Type = OutboxMessage.TypeNameOf(typeof(TicketAnswered)),
                Payload = JsonSerializer.Serialize(reply),
                OccurredAt = reply.OccurredAt,
            });
        }
        await db.SaveChangesAsync(ct);
    }

    public async Task SetConsentAsync(CourierConsent consent, CancellationToken ct)
    {
        var row = await db.Consents.FindAsync([consent.CourierId], ct);
        if (row is null) db.Consents.Add(consent);
        else db.Entry(row).CurrentValues.SetValues(consent);
        await db.SaveChangesAsync(ct);
    }

    public async Task<bool> ApplyAsync(PartnerRequest request, CancellationToken ct)
    {
        var since = request.CreatedAt.AddHours(-1);
        if (await db.Applications.CountAsync(x => x.Phone == request.Phone && x.CreatedAt >= since, ct) >= 3) return false;
        db.Applications.Add(request);
        await db.SaveChangesAsync(ct);
        return true;
    }
}
