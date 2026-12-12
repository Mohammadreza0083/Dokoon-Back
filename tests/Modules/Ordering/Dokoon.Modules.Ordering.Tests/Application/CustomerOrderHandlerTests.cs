using Dokoon.Modules.Media.Contracts;
using Dokoon.Modules.Ordering.Application.CustomerOrders;
using Dokoon.Modules.Ordering.Domain.Orders;
using Microsoft.Extensions.Time.Testing;

namespace Dokoon.Modules.Ordering.Tests.Application;

public sealed class CustomerOrderHandlerTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 11, 12, 0, 0, TimeSpan.Zero);
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private readonly ICustomerOrderStore _orders = Substitute.For<ICustomerOrderStore>();
    private readonly IUploadQuery _uploads = Substitute.For<IUploadQuery>();
    private readonly Guid _orderId = Ids.New();
    private readonly Guid _userId = Ids.New();

    [Fact]
    public async Task Customer_cancellation_persists_the_reason_and_returns_the_canceled_status()
    {
        Owned(OrderStatus.Placed);
        var canceled = new CustomerOrderChange(_orderId, OrderStatus.CanceledByCustomer, 0);
        _orders.CancelAsync(_orderId, _userId, "other", "Changed plans", Now, Ct)
            .Returns(Result<CustomerOrderChange>.Success(canceled));

        var command = new CancelOrderCommand(_orderId, _userId, "other", "Changed plans");
        var result = await new CancelOrderHandler(_orders, new FakeTimeProvider(Now)).Handle(command, Ct);

        result.Value.ShouldBe(canceled);
        await _orders.Received(1).CancelAsync(_orderId, _userId, "other", "Changed plans", Now, Ct);
    }

    [Theory]
    [InlineData(false, "NOT_FOUND")]
    [InlineData(true, "CANCEL_NOT_ALLOWED")]
    public async Task Cancellation_does_not_write_when_not_owned_or_already_preparing(bool owned, string code)
    {
        if (owned) Owned(OrderStatus.Preparing);
        else _orders.GetOwnedAsync(_orderId, _userId, Ct).Returns((CustomerOrderForChanges?)null);

        var command = new CancelOrderCommand(_orderId, _userId, "mistake");
        var result = await new CancelOrderHandler(_orders, new FakeTimeProvider(Now)).Handle(command, Ct);

        result.Error.Code.ShouldBe(code);
        await _orders.DidNotReceiveWithAnyArgs().CancelAsync(default, default, default!, default, default, default);
    }

    [Fact]
    public async Task A_delivered_order_without_a_courier_discards_courier_stars()
    {
        Owned(OrderStatus.Delivered);
        var id = Ids.New();
        _orders.AddRatingAsync(Arg.Any<OrderRating>(), Ct).Returns(id);

        var command = new RateOrderCommand(_orderId, _userId, 5, 1, "Great");
        var result = await new RateOrderHandler(_orders, new FakeTimeProvider(Now)).Handle(command, Ct);

        result.Value.ShouldBe(id);
        await _orders.Received(1).AddRatingAsync(new OrderRating(_orderId, _userId, 5, null, "Great", Now), Ct);
    }

    [Theory]
    [InlineData(OrderStatus.Preparing, false, "ORDER_NOT_DELIVERED")]
    [InlineData(OrderStatus.Delivered, true, "ALREADY_RATED")]
    public async Task Rating_preconditions_block_persistence(OrderStatus status, bool rated, string code)
    {
        Owned(status, ratedAt: rated ? Now.AddMinutes(-1) : null);

        var command = new RateOrderCommand(_orderId, _userId, 5);
        var result = await new RateOrderHandler(_orders, new FakeTimeProvider(Now)).Handle(command, Ct);

        result.Error.Code.ShouldBe(code);
        await _orders.DidNotReceiveWithAnyArgs().AddRatingAsync(default!, default);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Reports_only_store_photos_owned_by_the_customer(bool ownPhoto)
    {
        Owned(OrderStatus.Delivered);
        var id = Ids.New();
        var photo = Ids.New();
        _uploads.GetOwnedAsync(photo, _userId, Ct)
            .Returns(ownPhoto ? new UploadInfo(photo, "fixture/photo", "image/png") : null);
        _orders.AddReportAsync(Arg.Any<OrderReport>(), Ct).Returns(id);

        var command = new ReportOrderCommand(_orderId, _userId, "missing", "Missing side", [photo]);
        var result = await new ReportOrderHandler(_orders, _uploads, new FakeTimeProvider(Now)).Handle(command, Ct);

        if (ownPhoto)
        {
            result.Value.ShouldBe(id);
            await _orders.Received(1).AddReportAsync(Arg.Is<OrderReport>(report =>
                report.OrderId == _orderId && report.UserId == _userId && report.TypeId == "missing"
                && report.Text == "Missing side" && report.PhotoUploadIds.SequenceEqual(command.PhotoUploadIds)), Ct);
        }
        else
        {
            result.Error.Code.ShouldBe("UPLOAD_NOT_FOUND");
            await _orders.DidNotReceiveWithAnyArgs().AddReportAsync(default!, default);
        }
    }

    [Fact]
    public async Task The_fourth_report_is_rejected_without_writing()
    {
        Owned(OrderStatus.Delivered, reportCount: 3);

        var command = new ReportOrderCommand(_orderId, _userId, "missing", "Missing side", []);
        var result = await new ReportOrderHandler(_orders, _uploads, new FakeTimeProvider(Now)).Handle(command, Ct);

        result.Error.Code.ShouldBe("REPORT_LIMIT");
        await _orders.DidNotReceiveWithAnyArgs().AddReportAsync(default!, default);
    }

    private void Owned(OrderStatus status, DateTimeOffset? ratedAt = null, int reportCount = 0)
        => _orders.GetOwnedAsync(_orderId, _userId, Ct)
            .Returns(new CustomerOrderForChanges(_orderId, Ids.New(), status, null, ratedAt, reportCount));
}
