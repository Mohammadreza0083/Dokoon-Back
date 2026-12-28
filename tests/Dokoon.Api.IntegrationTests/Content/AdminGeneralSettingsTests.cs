using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Dokoon.Api.IntegrationTests.Payments;
using Dokoon.BuildingBlocks.Application.Security;
using Dokoon.Modules.Content.Application.Admin;
using Dokoon.Modules.Content.Infrastructure.Persistence;
using Dokoon.SharedKernel;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Dokoon.Api.IntegrationTests.Content;

public sealed class AdminGeneralSettingsTests(ApiStackFixture fixture) : IClassFixture<ApiStackFixture>
{
    private const string Route = "/v1/admin/settings/general";
    private const string FixtureSheba = "IR890000000000000012344567";
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task General_settings_are_super_only_and_publish_the_same_public_configuration_and_legal_pages()
    {
        using var anonymous = fixture.Api.CreateClient();
        using var guest = await anonymous.GetAsync(Route, Ct);
        guest.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);

        var (admin, _) = await AdminRefundEndpointTests.SignedInAdminAsync(fixture, Ct, ContentAdminPolicy.Manage);
        using var signedIn = admin;
        var assignment = new AdminScope();
        var password = Ids.New().ToString("N");
        await using var api = fixture.Api.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.AddSingleton<IAdminCityScope>(assignment);
            services.AddSingleton<IAdminRiskConfirmation>(new Confirmation(password));
        }));
        using var client = api.CreateClient(new WebApplicationFactoryClientOptions { BaseAddress = new Uri("https://localhost") });
        client.DefaultRequestHeaders.Authorization = signedIn.DefaultRequestHeaders.Authorization;

        using var initial = await client.GetAsync(Route, Ct);
        initial.StatusCode.ShouldBe(HttpStatusCode.OK);
        var initialConfig = await ReadAsync(client, "/v1/app/config");
        var update = new
        {
            brand = "Fixture brand",
            minVersion = "8.2.1",
            terms = "Customer fixture terms",
            privacy = "Fixture privacy",
            partnerTerms = "Fixture restaurant agreement",
            settlementHolder = "Fixture company",
            settlementSheba = FixtureSheba,
            reason = "  Replace published general settings  ",
            password,
        };

        using var invalid = await SaveAsync(client, Ids.New(), update with { settlementSheba = FixtureSheba[..^1] + "8" });
        invalid.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        using var wrongPassword = await SaveAsync(client, Ids.New(), update with { password = Ids.New().ToString("N") });
        wrongPassword.StatusCode.ShouldBe(HttpStatusCode.BadRequest);

        var key = Ids.New();
        using var saved = await SaveAsync(client, key, update);
        saved.StatusCode.ShouldBe(HttpStatusCode.OK, await saved.Content.ReadAsStringAsync(Ct));
        var raw = await saved.Content.ReadAsStringAsync(Ct);
        raw.ShouldNotContain(FixtureSheba);
        using var savedJson = JsonDocument.Parse(raw);
        var item = savedJson.RootElement;
        item.TryGetProperty("settlementSheba", out _).ShouldBeFalse();
        item.GetProperty("settlementShebaMasked").GetString().ShouldBe(Sheba.Create(FixtureSheba).Value.Masked);
        var version = item.GetProperty("partnerTermsVersion").GetString();
        version.ShouldNotBeNullOrWhiteSpace();

        var publicConfig = await ReadAsync(client, "/v1/app/config");
        publicConfig.GetProperty("minVersion").GetString().ShouldBe(update.minVersion);
        JsonElement.DeepEquals(publicConfig.GetProperty("maps"), initialConfig.GetProperty("maps")).ShouldBeTrue();
        (await ReadAsync(client, "/v1/content/terms")).GetProperty("body").GetString().ShouldBe(update.terms);
        (await ReadAsync(client, "/v1/content/privacy")).GetProperty("body").GetString().ShouldBe(update.privacy);
        var partner = await ReadAsync(client, "/v1/r/terms");
        partner.GetProperty("body").GetString().ShouldBe(update.partnerTerms);
        partner.GetProperty("version").GetString().ShouldBe(version);

        using var same = await SaveAsync(client, Ids.New(), new
        {
            brand = "Updated fixture brand",
            update.minVersion,
            update.terms,
            update.privacy,
            update.partnerTerms,
            update.settlementHolder,
            update.reason,
            password,
        });
        same.StatusCode.ShouldBe(HttpStatusCode.OK);
        var current = await ReadAsync(client, Route);
        current.GetProperty("brand").GetString().ShouldBe("Updated fixture brand");
        current.GetProperty("partnerTermsVersion").GetString().ShouldBe(version);
        current.GetProperty("settlementShebaMasked").GetString().ShouldBe(item.GetProperty("settlementShebaMasked").GetString());

        await using (var scope = fixture.Api.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ContentDbContext>();
            var rows = await db.Database.SqlQueryRaw<string>("""
                SELECT row_to_json(revision)::text AS "Value"
                FROM content.general_settings_revisions AS revision ORDER BY id
                """).ToArrayAsync(Ct);
            rows.Length.ShouldBe(2);
            rows.ShouldAllBe(row => !row.Contains(FixtureSheba, StringComparison.Ordinal) && !row.Contains(password, StringComparison.Ordinal));
            using var first = JsonDocument.Parse(rows[0]);
            first.RootElement.GetProperty("reason").GetString().ShouldBe("Replace published general settings");
            first.RootElement.GetProperty("before_json").GetProperty("minVersion").GetString()
                .ShouldBe(initialConfig.GetProperty("minVersion").GetString());
            first.RootElement.GetProperty("after_json").GetProperty("minVersion").GetString().ShouldBe(update.minVersion);
        }

        assignment.CityId = Ids.New();
        using var cityCannotRead = await client.GetAsync(Route, Ct);
        cityCannotRead.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        using var cityCannotReplay = await SaveAsync(client, key, update);
        cityCannotReplay.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    private static async Task<JsonElement> ReadAsync(HttpClient client, string path)
    {
        using var response = await client.GetAsync(path, Ct);
        response.StatusCode.ShouldBe(HttpStatusCode.OK, await response.Content.ReadAsStringAsync(Ct));
        return await response.Content.ReadFromJsonAsync<JsonElement>(Ct);
    }

    private static async Task<HttpResponseMessage> SaveAsync(HttpClient client, Guid key, object body)
    {
        using var request = new HttpRequestMessage(HttpMethod.Put, Route) { Content = JsonContent.Create(body) };
        request.Headers.Add("Idempotency-Key", key.ToString());
        return await client.SendAsync(request, Ct);
    }

    private sealed class AdminScope : IAdminCityScope
    {
        public Guid? CityId { get; set; }

        public Task<AdminCityScope?> GetAsync(Guid actorUserId, CancellationToken ct)
            => Task.FromResult<AdminCityScope?>(new AdminCityScope(CityId));
    }

    private sealed class Confirmation(string expected) : IAdminRiskConfirmation
    {
        public Task<Result> VerifyAsync(Guid actorUserId, string password, CancellationToken ct)
            => Task.FromResult(password == expected ? Result.Success() : Result.Failure(AdminActionErrors.InvalidPassword));
    }
}
