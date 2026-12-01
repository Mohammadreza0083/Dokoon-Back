using Dokoon.BuildingBlocks.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using NetTopologySuite.Geometries;

namespace Dokoon.BuildingBlocks.Infrastructure.IntegrationTests;

public sealed record TestOrderPlaced(Guid EventId, DateTimeOffset OccurredAt, Guid OrderId, string CustomerName) : IDomainEvent;

public sealed class TestOrder : AggregateRoot<Guid>
{
    private TestOrder() { }
    public TestOrder(Guid id, string customerName, DateTimeOffset placedAt, Point location)
    { Id = id; CustomerName = customerName; PlacedAt = placedAt; Location = location; }
    public string CustomerName { get; private set; } = "";
    public DateTimeOffset PlacedAt { get; private set; }
    public Point Location { get; private set; } = null!;
    public void Place() => Raise(new TestOrderPlaced(Ids.New(), PlacedAt, Id, CustomerName));
}

public sealed class TestDbContext(DbContextOptions<TestDbContext> o) : ModuleDbContext(o, "testmod")
{
    public DbSet<TestOrder> Orders => Set<TestOrder>();
    public static TestDbContext Create(string cs)
        => new(new DbContextOptionsBuilder<TestDbContext>().UseDokoonPostgres(cs, "testmod", typeof(TestDbContext).Assembly).Options);
}

public sealed class BadEntity { public Guid Id { get; set; } public DateTime CreatedAt { get; set; } }
public sealed class BadDbContext(DbContextOptions<BadDbContext> o) : ModuleDbContext(o, "bad")
{
    public DbSet<BadEntity> Items => Set<BadEntity>();
}
