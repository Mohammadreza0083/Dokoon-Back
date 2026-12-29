using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Dokoon.BuildingBlocks.Application.Events;
using Dokoon.Modules.Finance.Domain;
using Dokoon.Modules.Finance.Infrastructure;
using Dokoon.Modules.Ordering.Contracts;
using Dokoon.Modules.Payments.Contracts;
using Dokoon.SharedKernel;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Dokoon.Api.IntegrationTests.Ordering;

public sealed class RestaurantDebtPaymentTests(ApiStackFixture fx) : IClassFixture<ApiStackFixture>
{
    private const string Path = "/v1/r/debt/payment";

    [Fact]
    public async Task Payment_route_is_private_and_checks_live_debt_and_idempotency()
    {
        var ct = TestContext.Current.CancellationToken;
        var data = await new OrderingTestData(fx).CheckoutAsync(ct);
        using var customer = data.Customer;
        using var manager = data.Manager;
        using var guest = fx.Api.Client();
        using var anonymous = await StartAsync(guest, 1, ct);
        anonymous.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        using var forbidden = await StartAsync(customer, 1, ct);
        forbidden.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        using var keyless = await manager.PostAsJsonAsync(Path, new { amount = 1 }, ct);
        keyless.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        using var noDebt = await StartAsync(manager, 1, ct);
        await OrderingTestData.ErrorAsync(noDebt, HttpStatusCode.Conflict, "NO_DEBT", ct);
        await SeedDebtAsync(data.Restaurant.Id, data.City.CityId, 100, ct);
        using var excessive = await StartAsync(manager, 101, ct);
        await OrderingTestData.ErrorAsync(excessive, HttpStatusCode.UnprocessableEntity, "AMOUNT_INVALID", ct);
    }

    [Fact]
    public async Task Concurrent_and_replayed_payments_are_preserved_and_cash_reopens()
    {
        var ct = TestContext.Current.CancellationToken;
        var data = await new OrderingTestData(fx).CheckoutAsync(ct);
        using var customer = data.Customer;
        using var manager = data.Manager;
        await SeedDebtAsync(data.Restaurant.Id, data.City.CityId, 100, ct);
        await using (var scope = fx.Api.Services.CreateAsyncScope())
        {
            var gate = scope.ServiceProvider.GetRequiredService<IRestaurantCashDebtGate>();
            (await gate.BlocksCashAsync(data.Restaurant.Id, 100, ct)).ShouldBeTrue();
        }

        var now = fx.Api.Services.GetRequiredService<TimeProvider>().GetUtcNow();
        var first = new RestaurantDebtPaid(Ids.New(), now, Ids.New(), data.Restaurant.Id, 75, "test");
        var second = new RestaurantDebtPaid(Ids.New(), now, Ids.New(), data.Restaurant.Id, 75, "test");
        await Task.WhenAll(ConsumeAsync(first, ct), ConsumeAsync(first, ct), ConsumeAsync(second, ct));
        await using (var db = FinanceDbContext.Create(fx.AppConnection))
        {
            var rows = await db.DebtPayments.Where(row => row.RestaurantId == data.Restaurant.Id).ToArrayAsync(ct);
            rows.Length.ShouldBe(2);
            rows.Sum(row => row.Amount).ShouldBe(150);
        }

        var debt = await manager.GetFromJsonAsync<JsonElement>("/v1/r/debt", ct);
        debt.GetProperty("outstanding").GetInt64().ShouldBe(0);
        debt.GetProperty("lastOffsets").GetArrayLength().ShouldBe(0);
        await using (var scope = fx.Api.Services.CreateAsyncScope())
        {
            var gate = scope.ServiceProvider.GetRequiredService<IRestaurantCashDebtGate>();
            (await gate.BlocksCashAsync(data.Restaurant.Id, 100, ct)).ShouldBeFalse();
        }

        var settlements = await manager.GetFromJsonAsync<JsonElement>("/v1/r/settlements", ct);
        settlements[0].GetProperty("debtPayments").GetInt64().ShouldBe(150);
        settlements[0].GetProperty("net").GetInt64().ShouldBe(50);
    }

    private async Task SeedDebtAsync(Guid restaurantId, Guid cityId, long debt, CancellationToken ct)
    {
        await using var db = FinanceDbContext.Create(fx.AppConnection);
        db.Statements.Add(FrozenRestaurantStatement.Freeze(restaurantId, cityId, "Cafe", Ids.New(),
            fx.Api.Services.GetRequiredService<TimeProvider>().GetUtcNow(), "Synthetic carry", [], debt));
        await db.SaveChangesAsync(ct);
    }

    private async Task ConsumeAsync(RestaurantDebtPaid paid, CancellationToken ct)
    {
        await using var scope = fx.Api.Services.CreateAsyncScope();
        var consumer = scope.ServiceProvider.GetRequiredService<IIntegrationEventConsumer<RestaurantDebtPaid>>();
        await consumer.HandleAsync(paid, ct);
    }

    private static async Task<HttpResponseMessage> StartAsync(HttpClient client, long amount, CancellationToken ct)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, Path) { Content = JsonContent.Create(new { amount }) };
        request.Headers.Add("Idempotency-Key", Ids.New().ToString());
        return await client.SendAsync(request, ct);
    }
}
