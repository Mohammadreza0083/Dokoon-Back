using System.Data.Common;
using System.Net;
using Dokoon.Api.IntegrationTests.Catalog;
using Dokoon.Api.IntegrationTests.Ordering;
using Dokoon.Modules.Promotions.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;

namespace Dokoon.Api.IntegrationTests.Promotions;

public sealed class HomeBannersTests(ApiStackFixture fx) : IClassFixture<ApiStackFixture>
{
    [Fact]
    public async Task Home_combines_city_banners_and_restaurant_highlights()
    {
        var ct = TestContext.Current.CancellationToken;
        var draft = await new OrderingTestData(fx).CheckoutAsync(ct);
        var data = new PromotionTestData(fx);
        var city = draft.City.CityId;
        var restaurant = draft.Restaurant.Id;
        // A campaign badge that the admin wrote wins over the automatic discount badge.
        var catalog = new CatalogTestData(fx);
        var category = await catalog.CategoryAsync(restaurant, "Deals", 9, ct);
        await catalog.FoodAsync(restaurant, category.Id, "Deal", 200_000, ct,
            discount: new Dokoon.Modules.Catalog.Domain.Menu.DiscountInput(150_000, Dokoon.Modules.Catalog.Domain.Menu.DiscountLabel.Special, null));
        await data.CampaignAsync("Homepage", city, restaurant, ct);
        await data.CampaignAsync("Detail only", city, restaurant, ct, home: false, priority: 2);
        await data.CampaignAsync("Expired", city, restaurant, ct, expired: true);
        await data.PromoAsync("REST1", ct, restaurants: [restaurant], cities: [city], title: "Restaurant offer");
        await data.PromoAsync("GLOBAL", ct, value: 100_000, title: "Global code");
        using var response = await draft.Customer.GetAsync($"/v1/home?cityId={city}", ct);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        var body = await OrderingTestData.JsonAsync(response, ct);
        body.GetProperty("banners").EnumerateArray().ToArray().ShouldHaveSingleItem()
            .GetProperty("title").GetString().ShouldBe("Homepage");
        var card = body.GetProperty("sections").EnumerateArray()
            .SelectMany(s => s.GetProperty("restaurants").EnumerateArray())
            .First(c => c.GetProperty("id").GetGuid() == restaurant);
        card.GetProperty("badge").GetProperty("tone").GetString().ShouldBe("amber");
        card.GetProperty("offer").GetString().ShouldBe("Restaurant offer");
    }

    [Fact]
    public async Task A_twenty_card_page_uses_two_batched_promotion_queries()
    {
        var ct = TestContext.Current.CancellationToken;
        var catalog = new CatalogTestData(fx);
        var city = await catalog.CityAsync(ct);
        for (var i = 0; i < 20; i++)
        {
            await catalog.RestaurantAsync(city, ct);
        }

        var commands = new PromotionCommandCounter();
        await using var api = fx.CreatePaymentApi(configureServices: services =>
            services.AddDbContext<PromotionsDbContext>((_, builder) => builder.AddInterceptors(commands)));
        using var guest = api.Client();
        var path = FormattableString.Invariant($"/v1/restaurants?limit=20&lat={city.Center.Lat}&lng={city.Center.Lng}");
        using var response = await guest.GetAsync(path, ct);
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        (await OrderingTestData.JsonAsync(response, ct)).GetProperty("items").GetArrayLength().ShouldBe(20);
        commands.Count.ShouldBe(2);
    }

    private sealed class PromotionCommandCounter : DbCommandInterceptor
    {
        private int _count;
        public int Count => Volatile.Read(ref _count);

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(DbCommand command, CommandEventData eventData,
            InterceptionResult<DbDataReader> result, CancellationToken cancellationToken = default)
        {
            if (command.CommandText.Contains(".campaigns", StringComparison.Ordinal)
                || command.CommandText.Contains(".promo_codes", StringComparison.Ordinal))
            {
                Interlocked.Increment(ref _count);
            }

            return base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
        }
    }
}
