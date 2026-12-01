namespace Dokoon.SharedKernel.Tests;

public sealed class EntityTests
{
    private sealed record Placed(Guid EventId, DateTimeOffset OccurredAt) : IDomainEvent;
    private sealed class Order : AggregateRoot<Guid>
    {
        public Order(Guid id) { Id = id; }
        public void Place() => Raise(new Placed(Ids.New(), DateTimeOffset.UnixEpoch));
    }
    private sealed class Other : Entity<Guid> { public Other(Guid id) { Id = id; } }

    [Fact]
    public void Same_type_and_id_are_equal()
    {
        var id = Ids.New();
        new Order(id).ShouldBe(new Order(id));
        (new Order(id) == new Order(id)).ShouldBeTrue();
    }

    [Fact]
    public void Different_types_with_same_id_are_not_equal()
    {
        var id = Ids.New();
        new Order(id).Equals(new Other(id)).ShouldBeFalse();
    }

    [Fact]
    public void Aggregate_collects_and_clears_events()
    {
        var o = new Order(Ids.New());
        o.Place();
        o.DomainEvents.Count.ShouldBe(1);
        o.ClearDomainEvents();
        o.DomainEvents.ShouldBeEmpty();
    }

    [Fact]
    public void Ids_are_uuid_v7() => Ids.New().Version.ShouldBe(7);
}
