using Dokoon.Modules.Ordering.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Dokoon.Api.IntegrationTests.Ordering;

public sealed class OrderNumberSequenceTests(ApiStackFixture fx) : IClassFixture<ApiStackFixture>
{
    [Fact]
    public async Task The_application_role_can_allocate_distinct_numbers_from_1001_onward()
    {
        var ct = TestContext.Current.CancellationToken;

        var numbers = await Task.WhenAll(NextAsync(), NextAsync());

        numbers.Distinct().Count().ShouldBe(2);
        numbers.ShouldAllBe(number => number >= 1001);

        async Task<long> NextAsync()
        {
            await using var db = OrderingDbContext.Create(fx.AppConnection);
            return await db.Database.SqlQuery<long>($"SELECT nextval('ordering.order_number_seq') AS \"Value\"").SingleAsync(ct);
        }
    }
}
