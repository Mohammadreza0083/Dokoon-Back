using Dokoon.BuildingBlocks.Application.Security;
using Dokoon.Modules.Notifications.Application.Broadcasts;
using Dokoon.Modules.Notifications.Infrastructure;
using Dokoon.SharedKernel;

namespace Dokoon.Modules.Notifications.Tests;

public sealed class AdminBroadcastTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Queue_denies_an_unassigned_admin_and_another_city_before_accessing_the_queue()
    {
        var city = Ids.New();
        var queue = new TestBroadcastJobs();
        var request = new QueueBroadcast(Ids.New(), Input(Ids.New()));
        var absent = await new AdminBroadcastHandler(new TestScope(null), queue).Handle(request, Ct);
        var other = await new AdminBroadcastHandler(new TestScope(new AdminCityScope(city)), queue).Handle(request, Ct);

        absent.Error.Code.ShouldBe(CommonErrors.Forbidden.Code);
        other.Error.Code.ShouldBe(CommonErrors.Forbidden.Code);
        queue.QueueCalled.ShouldBeFalse();
    }

    [Fact]
    public async Task Missing_city_uses_the_admin_assignment_and_status_read_passes_the_same_scope()
    {
        var city = Ids.New();
        var actor = Ids.New();
        var queue = new TestBroadcastJobs();
        var handler = new AdminBroadcastHandler(new TestScope(new AdminCityScope(city)), queue);

        var created = await handler.Handle(new QueueBroadcast(actor, Input(null)), Ct);
        created.IsSuccess.ShouldBeTrue();
        queue.QueueCity.ShouldBe(city);

        var read = await handler.Handle(new GetBroadcast(actor, created.Value.Id), Ct);
        read.IsSuccess.ShouldBeTrue();
        queue.ReadCity.ShouldBe(city);
    }

    [Fact]
    public async Task Unconfigured_delivery_returns_service_unavailable_without_accepting_a_job()
    {
        var city = Ids.New();
        var handler = new AdminBroadcastHandler(new TestScope(new AdminCityScope(city)), new DisabledBroadcastJobs());

        var result = await handler.Handle(new QueueBroadcast(Ids.New(), Input(null)), Ct);

        result.IsFailure.ShouldBeTrue();
        result.Error.Kind.ShouldBe(ErrorKind.ServiceUnavailable);
        result.Error.Code.ShouldBe("BROADCAST_UNAVAILABLE");

        var missing = await handler.Handle(new GetBroadcast(Ids.New(), Ids.New()), Ct);
        missing.Error.Code.ShouldBe(CommonErrors.NotFound.Code);
    }

    private static BroadcastInput Input(Guid? cityId)
        => new("couriers", cityId, "push", "Service update", "A routine service update.", "Operational notice");

    private sealed class TestScope(AdminCityScope? scope) : IAdminCityScope
    {
        public Task<AdminCityScope?> GetAsync(Guid actorUserId, CancellationToken ct) => Task.FromResult(scope);
    }

    private sealed class TestBroadcastJobs : IAdminBroadcastJobs
    {
        private readonly BroadcastJob job = new(Ids.New(), "queued", 0, 0);
        public bool QueueCalled { get; private set; }
        public Guid? QueueCity { get; private set; }
        public Guid? ReadCity { get; private set; }

        public Task<Result<BroadcastJob>> QueueAsync(Guid actorUserId, BroadcastInput input, CancellationToken ct)
        {
            QueueCalled = true;
            QueueCity = input.CityId;
            return Task.FromResult<Result<BroadcastJob>>(job);
        }

        public Task<BroadcastJob?> FindAsync(Guid id, Guid? cityId, CancellationToken ct)
        {
            ReadCity = cityId;
            return Task.FromResult<BroadcastJob?>(id == job.Id ? job : null);
        }
    }
}
