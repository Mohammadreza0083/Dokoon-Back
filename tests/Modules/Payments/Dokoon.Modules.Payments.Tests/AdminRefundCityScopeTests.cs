using Dokoon.BuildingBlocks.Application.Paging;
using Dokoon.BuildingBlocks.Application.Security;
using Dokoon.Modules.Identity.Contracts;
using Dokoon.Modules.Ordering.Contracts;
using Dokoon.Modules.Payments.Application.Refunds;
using Dokoon.Modules.Payments.Domain.Refunds;
using Dokoon.SharedKernel;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using NSubstitute;

namespace Dokoon.Modules.Payments.Tests;

public sealed class AdminRefundCityScopeTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 29, 12, 0, 0, TimeSpan.Zero);
    private readonly Guid _actor = Ids.New();
    private readonly Guid _city = Ids.New();
    private readonly Guid _otherCity = Ids.New();
    private readonly IAdminRefundStore _refunds = Substitute.For<IAdminRefundStore>();
    private readonly IAdminCityScope _scopes = Substitute.For<IAdminCityScope>();
    private readonly IOrderPaymentView _orders = Substitute.For<IOrderPaymentView>();
    private readonly IAdminAuditLog _audit = Substitute.For<IAdminAuditLog>();
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task City_refund_pages_skip_foreign_and_orphan_rows_before_paging()
    {
        _scopes.GetAsync(_actor, Ct).Returns(new AdminCityScope(_city));
        var own = Enumerable.Range(1, 21).Select(i => Row(i)).ToArray();
        var foreign = Enumerable.Range(30, 24).Select(i => Row(i)).ToArray();
        var orphan = Row(60);
        Seed([.. own, .. foreign, orphan], [.. own.Select(refund => Order(refund, _city)), .. foreign.Select(refund => Order(refund, _otherCity))]);
        using var services = Services();
        var handler = ActivatorUtilities.CreateInstance<ListRefundsQueryHandler>(services);

        var first = (await handler.Handle(new ListRefundsQuery("manual_required", null, _actor), Ct)).Value;
        first.Items.Select(row => row.Id).ShouldBe(own.Reverse().Take(20).Select(row => row.Id));
        first.NextCursor.ShouldNotBeNull();
        var second = (await handler.Handle(new ListRefundsQuery("manual_required", first.NextCursor, _actor), Ct)).Value;
        second.Items.ShouldHaveSingleItem().Id.ShouldBe(own[0].Id);
        second.NextCursor.ShouldBeNull();
    }

    [Fact]
    public async Task Global_refund_list_can_include_every_city_and_orphan()
    {
        _scopes.GetAsync(_actor, Ct).Returns(new AdminCityScope(null));
        var own = Row(1);
        var foreign = Row(2);
        var orphan = Row(3);
        Seed([own, foreign, orphan], [Order(own, _city), Order(foreign, _otherCity)]);
        using var services = Services();
        var result = (await ActivatorUtilities.CreateInstance<ListRefundsQueryHandler>(services)
            .Handle(new ListRefundsQuery(null, null, _actor), Ct)).Value;

        result.Items.Select(row => row.Id).ShouldBe(new[] { orphan.Id, foreign.Id, own.Id });
        result.NextCursor.ShouldBeNull();
    }

    [Fact]
    public async Task Unassigned_admin_cannot_read_or_complete_refunds()
    {
        _scopes.GetAsync(_actor, Ct).Returns((AdminCityScope?)null);
        var refund = Row(1);
        Seed([refund], [Order(refund, _city)]);
        using var services = Services();
        (await ActivatorUtilities.CreateInstance<ListRefundsQueryHandler>(services)
            .Handle(new ListRefundsQuery(null, null, _actor), Ct)).Error.ShouldBe(CommonErrors.Forbidden);
        (await ActivatorUtilities.CreateInstance<CompleteRefundCommandHandler>(services)
            .Handle(new CompleteRefundCommand(refund.Id, "BANK-REF", _actor), Ct)).Error.ShouldBe(CommonErrors.Forbidden);
        _refunds.ReceivedCalls().ShouldBeEmpty();
        _audit.ReceivedCalls().ShouldBeEmpty();
    }

    [Theory]
    [InlineData("own", true)]
    [InlineData("other", false)]
    [InlineData("orphan", false)]
    [InlineData("global", true)]
    public async Task Completion_checks_city_before_mutation_or_audit(string assignment, bool permitted)
    {
        var refund = Row(1);
        _scopes.GetAsync(_actor, Ct).Returns(new AdminCityScope(assignment == "global" ? null : _city));
        Seed([refund], assignment == "orphan" ? [] : [Order(refund, assignment == "own" ? _city : _otherCity)]);
        using var services = Services();
        var result = await ActivatorUtilities.CreateInstance<CompleteRefundCommandHandler>(services)
            .Handle(new CompleteRefundCommand(refund.Id, "BANK-REF", _actor), Ct);

        if (permitted)
        {
            result.IsSuccess.ShouldBeTrue();
            refund.Status.ShouldBe(RefundStatus.Succeeded);
            await _audit.Received(1).WriteAsync(_actor, "payments.refund.completed", refund.Id.ToString(), Ct);
        }
        else
        {
            result.Error.ShouldBe(CommonErrors.NotFound);
            refund.Status.ShouldBe(RefundStatus.ManualRequired);
            _audit.ReceivedCalls().ShouldBeEmpty();
        }
    }

    private ServiceProvider Services() => new ServiceCollection().AddSingleton(_refunds).AddSingleton(_scopes)
        .AddSingleton(_orders).AddSingleton(_audit).AddSingleton<TimeProvider>(new FakeTimeProvider(Now)).BuildServiceProvider();

    private void Seed(Refund[] refunds, OrderPaymentView[] orders)
    {
        _refunds.ListAsync(Arg.Any<RefundStatus?>(), Arg.Any<CursorPosition?>(), Arg.Any<int>(), Ct).Returns(call =>
        {
            var before = call.ArgAt<CursorPosition?>(1);
            return refunds.Where(row => !before.HasValue || row.CreatedAt < before.Value.SortKey)
                .OrderByDescending(row => row.CreatedAt).Take(call.ArgAt<int>(2)).ToArray();
        });
        _refunds.LockAsync(Arg.Any<Guid>(), Ct).Returns(call => refunds.SingleOrDefault(row => row.Id == call.Arg<Guid>()));
        _orders.GetAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Ct).Returns(call => orders
            .Where(row => call.Arg<IReadOnlyCollection<Guid>>().Contains(row.OrderId)).ToArray());
        _refunds.ClearReceivedCalls();
    }

    private static Refund Row(int age)
    {
        var row = Refund.Request(Ids.New(), Ids.New(), 100, "fixture", Now.AddMinutes(age));
        row.RequireManual(Now);
        return row;
    }

    private static OrderPaymentView Order(Refund row, Guid city) => new(row.OrderId, "REJECTED", "paid", Ids.New(), 100, null, city);
}
