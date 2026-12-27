using Dokoon.BuildingBlocks.Application.Security;
using Dokoon.Modules.Promotions.Application.Admin;
using Dokoon.Modules.Promotions.Domain.Promos;
using Dokoon.SharedKernel;

namespace Dokoon.Modules.Promotions.Tests;

public sealed class AdminCampaignCodeTests
{
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Code_list_applies_the_admin_city_before_the_requested_city(bool cityAdmin)
    {
        var requested = Ids.New();
        var scope = new AdminCityScope(cityAdmin ? Ids.New() : null);
        var store = new ListingStore();
        var handler = new DiscountAdminHandler(new FixedScope(scope), store, TimeProvider.System);
        var query = new ListAdminDiscountsQuery(Ids.New(), requested, null, "spring", 2, 10);

        var result = await handler.Handle(query, TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeTrue();
        store.Query.ShouldBe((scope, scope.CityId ?? requested, "SPRING", 10, 10));
    }

    [Fact]
    public async Task Code_list_normalizes_Persian_and_Arabic_digits_in_search()
    {
        var scope = new AdminCityScope(null);
        var store = new ListingStore();
        var handler = new DiscountAdminHandler(new FixedScope(scope), store, TimeProvider.System);
        var query = new ListAdminDiscountsQuery(Ids.New(), null, null, " spring\u06F2\u0660 ", 1, 20);

        var result = await handler.Handle(query, TestContext.Current.CancellationToken);

        result.IsSuccess.ShouldBeTrue();
        store.Query.Search.ShouldBe("SPRING20");
    }

    [Fact]
    public void Campaign_code_with_a_scope_and_expiry_calculates_discount()
    {
        var now = new DateTimeOffset(2026, 12, 20, 12, 0, 0, TimeSpan.Zero);
        var city = Ids.New();
        var created = PromoCode.CreateCampaign("CAMPAIGN20", "percent", 20, 15_000, 0, 100, 1, now, now.AddDays(1), city);

        created.IsSuccess.ShouldBeTrue();
        created.Value.CityIds.ShouldBe(new[] { city });
        created.Value.DiscountFor(100_000).ShouldBe(15_000);
        created.Value.SetActive(false, now).IsSuccess.ShouldBeTrue();
        created.Value.Active.ShouldBeFalse();
        created.Value.SetActive(true, now.AddDays(1)).IsFailure.ShouldBeTrue();
    }

    private sealed class FixedScope(AdminCityScope scope) : IAdminCityScope
    {
        public Task<AdminCityScope?> GetAsync(Guid actorUserId, CancellationToken ct) => Task.FromResult<AdminCityScope?>(scope);
    }

    private sealed class ListingStore : IAdminDiscountCodes
    {
        public (AdminCityScope Scope, Guid? City, string? Search, int Skip, int Take) Query { get; private set; }

        public Task<(int Total, IReadOnlyList<(PromoCode Code, int Used)> Rows)> ListAsync(AdminCityScope scope,
            Guid? cityFilter, string? search, int skip, int take, CancellationToken ct)
        {
            Query = (scope, cityFilter, search, skip, take);
            return Task.FromResult<(int, IReadOnlyList<(PromoCode, int)>)>((0, []));
        }

        public Task<(PromoCode Code, int Used)?> FindAsync(Guid id, AdminCityScope scope, CancellationToken ct)
            => throw new NotSupportedException();

        public Task<bool> TryAddAsync(PromoCode code, CancellationToken ct) => throw new NotSupportedException();
    }
}
