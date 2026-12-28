using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Dokoon.BuildingBlocks.Application.Security;
using Dokoon.BuildingBlocks.Web.Security;
using Dokoon.Modules.Catalog.Domain.Cuisines;
using Dokoon.Modules.Catalog.Infrastructure.Persistence;
using Dokoon.Modules.Geo.Contracts;
using Dokoon.Modules.Identity.Application.Admins;
using Dokoon.Modules.Identity.Domain.Admins;
using Dokoon.Modules.Identity.Domain.Otp;
using Dokoon.Modules.Identity.Infrastructure.Admins;
using Dokoon.Modules.Identity.Infrastructure.Persistence;
using Dokoon.Modules.Media.Contracts;
using Dokoon.SharedKernel;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using SkiaSharp;

namespace Dokoon.Api.IntegrationTests.Promotions;

public sealed class AdminBannerEndpointTests(ApiStackFixture fixture) : IClassFixture<ApiStackFixture>
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("GET", "/v1/admin/banners")]
    [InlineData("POST", "/v1/admin/banners")]
    [InlineData("GET", "/v1/admin/banner-destinations")]
    [InlineData("POST", "/v1/admin/uploads/banner-image")]
    public async Task Banner_routes_require_admin_authentication(string method, string path)
    {
        using var client = fixture.Api.CreateClient();
        using var request = new HttpRequestMessage(new HttpMethod(method), path);
        if (path == "/v1/admin/uploads/banner-image")
        {
            var form = new MultipartFormDataContent("anonymous-banner-boundary");
            form.Add(new ByteArrayContent([1]), "file", "banner.png");
            request.Content = form;
        }
        else if (method == "POST")
        {
            request.Content = JsonContent.Create(new { });
        }

        using var result = await client.SendAsync(request, TestContext.Current.CancellationToken);
        result.StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Admin_can_upload_a_banner_and_edit_it_within_the_assigned_city()
    {
        var city = Ids.New();
        var anotherCity = Ids.New();
        var assignment = new CityScope(city);
        var phone = ApiStackFixture.NewPhone();
        var password = Ids.New().ToString("N");
        Guid adminId;
        var category = Cuisine.Create("banner-food-" + Ids.New().ToString("N"), "Banner category", 1);
        await using (var scope = fixture.Api.Services.CreateAsyncScope())
        {
            var services = scope.ServiceProvider;
            var now = services.GetRequiredService<TimeProvider>().GetUtcNow();
            var admin = AdminUser.Create(PhoneNumber.Create(phone).Value, [AdminBannerPermissions.Manage], null, now).Value;
            admin.SetPasswordHash(services.GetRequiredService<IPasswordHasher>().Hash(password), now);
            adminId = admin.Id;
            var identity = services.GetRequiredService<IdentityDbContext>();
            identity.AdminUsers.Add(admin);
            await identity.SaveChangesAsync(Ct);
            var catalog = services.GetRequiredService<CatalogDbContext>();
            catalog.Cuisines.Add(category);
            await catalog.SaveChangesAsync(Ct);
        }

        await using var api = fixture.Api.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.AddSingleton<IAdminCityScope>(assignment);
            services.AddSingleton<IPublicCityNames>(new CityNames(city, anotherCity));
            services.PostConfigure<AdminPanelOptions>(options => options.Assignments[adminId.ToString("D")] = new AdminPanelAssignment
            {
                Role = "city",
                CityId = city,
                Name = "Banner administrator",
                Email = "banner-admin@example.invalid",
            });
        }));
        using var client = api.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
            HandleCookies = false,
        });
        client.DefaultRequestHeaders.Add("Origin", "https://admin.loghmechiapp.ir");
        client.DefaultRequestHeaders.Add(SessionCookie.ClientHeader, "admin-web");
        var csrf = await SignInAsync(client, phone, password);

        using var categories = await client.GetAsync($"/v1/admin/banner-destinations?cityId={anotherCity}", Ct);
        categories.StatusCode.ShouldBe(HttpStatusCode.OK);
        using var options = JsonDocument.Parse(await categories.Content.ReadAsStringAsync(Ct));
        options.RootElement.GetProperty("categories").EnumerateArray().ShouldContain(row =>
            row.GetProperty("id").GetGuid() == category.Id && row.GetProperty("name").GetString() == category.Title);

        using var deniedCsrf = await UploadAsync(client, Png(300, 100), Ids.New());
        deniedCsrf.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        client.DefaultRequestHeaders.Add(SessionCookie.CsrfHeader, csrf);
        client.DefaultRequestHeaders.Remove("Origin");
        client.DefaultRequestHeaders.Add("Origin", "https://panel.loghmechiapp.ir");
        using var deniedOrigin = await UploadAsync(client, Png(300, 100), Ids.New());
        deniedOrigin.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        client.DefaultRequestHeaders.Remove("Origin");
        client.DefaultRequestHeaders.Add("Origin", "https://admin.loghmechiapp.ir");

        using var rejectedShape = await UploadAsync(client, Png(100, 100), Ids.New());
        rejectedShape.StatusCode.ShouldBe(HttpStatusCode.BadRequest);

        var uploadKey = Ids.New();
        using var uploaded = await UploadAsync(client, Png(300, 100), uploadKey);
        uploaded.StatusCode.ShouldBe(HttpStatusCode.Created);
        using var image = JsonDocument.Parse(await uploaded.Content.ReadAsStringAsync(Ct));
        var imageId = image.RootElement.GetProperty("imageId").GetGuid();
        using var differentFile = await UploadAsync(client, Png(600, 200), uploadKey);
        differentFile.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);

        var tehran = TimeZoneInfo.FindSystemTimeZoneById(OperatingSystem.IsWindows() ? "Iran Standard Time" : "Asia/Tehran");
        var clock = api.Services.GetRequiredService<TimeProvider>();
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(clock.GetUtcNow(), tehran).DateTime);
        var draft = new
        {
            title = "Banner title",
            kind = "MAIN",
            cityId = city,
            imageId,
            startDay = today,
            endDay = today,
            destination = new { kind = "cat", id = category.Id, name = "Untrusted name" },
        };
        using var deniedCity = await WriteAsync(client, HttpMethod.Post, "/v1/admin/banners", draft with { cityId = anotherCity });
        deniedCity.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
        var createKey = Ids.New();
        using var created = await WriteAsync(client, HttpMethod.Post, "/v1/admin/banners", draft, createKey);
        created.StatusCode.ShouldBe(HttpStatusCode.Created);
        using var banner = JsonDocument.Parse(await created.Content.ReadAsStringAsync(Ct));
        var item = banner.RootElement;
        var bannerId = item.GetProperty("id").GetGuid();
        var imageUrl = item.GetProperty("imageUrl").GetString();
        item.GetProperty("destination").GetProperty("name").GetString().ShouldBe(category.Title);
        item.GetProperty("enabled").GetBoolean().ShouldBeTrue();

        using var list = await client.GetAsync($"/v1/admin/banners?cityId={anotherCity}", Ct);
        list.StatusCode.ShouldBe(HttpStatusCode.OK);
        using var items = JsonDocument.Parse(await list.Content.ReadAsStringAsync(Ct));
        items.RootElement.GetProperty("items").EnumerateArray().ShouldHaveSingleItem().GetProperty("id").GetGuid().ShouldBe(bannerId);

        var status = $"/v1/admin/banners/{bannerId}/status";
        using var disabled = await WriteAsync(client, HttpMethod.Post, status, new { enabled = false });
        disabled.StatusCode.ShouldBe(HttpStatusCode.OK);
        using var enabledOnEndDay = await WriteAsync(client, HttpMethod.Post, status, new { enabled = true });
        enabledOnEndDay.StatusCode.ShouldBe(HttpStatusCode.OK);

        var edit = new
        {
            title = "Updated banner",
            kind = "PROMO",
            cityId = city,
            startDay = today.AddDays(-1),
            endDay = today.AddDays(-1),
            destination = new { kind = "none" },
        };
        using var updated = await WriteAsync(client, HttpMethod.Put, $"/v1/admin/banners/{bannerId}", edit);
        updated.StatusCode.ShouldBe(HttpStatusCode.OK);
        using var updatedBody = JsonDocument.Parse(await updated.Content.ReadAsStringAsync(Ct));
        updatedBody.RootElement.GetProperty("imageUrl").GetString().ShouldBe(imageUrl);
        using var cannotEnableEnded = await WriteAsync(client, HttpMethod.Post, status, new { enabled = true });
        cannotEnableEnded.StatusCode.ShouldBe(HttpStatusCode.Conflict);

        assignment.City = anotherCity;
        using var replayOutsideCity = await WriteAsync(client, HttpMethod.Post, "/v1/admin/banners", draft, createKey);
        replayOutsideCity.StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    private static async Task<string> SignInAsync(HttpClient client, string phone, string password)
    {
        using var login = await client.PostAsJsonAsync("/v1/admin/auth/login", new { identifier = phone, password }, Ct);
        login.StatusCode.ShouldBe(HttpStatusCode.OK);
        using var challenge = JsonDocument.Parse(await login.Content.ReadAsStringAsync(Ct));
        using var verify = await client.PostAsJsonAsync("/v1/admin/auth/otp/verify", new
        {
            challengeId = challenge.RootElement.GetProperty("challengeId").GetGuid(),
            code = ApiStackFixture.Code.PadLeft(OtpPolicy.AdminWebCodeLength, '0'),
        }, Ct);
        verify.StatusCode.ShouldBe(HttpStatusCode.OK);
        var cookies = verify.Headers.GetValues("Set-Cookie").Select(header => header.Split(';', 2)[0]).ToArray();
        client.DefaultRequestHeaders.Add("Cookie", string.Join("; ", cookies));
        var csrf = cookies.Single(value => value.StartsWith(SessionCookie.ReadableCsrfCookie + "=", StringComparison.Ordinal));
        return Uri.UnescapeDataString(csrf.Split('=', 2)[1]);
    }

    private static byte[] Png(int width, int height)
    {
        using var bitmap = new SKBitmap(width, height);
        bitmap.Erase(SKColors.Coral);
        using var encoded = bitmap.Encode(SKEncodedImageFormat.Png, 100);
        return encoded.ToArray();
    }

    private static async Task<HttpResponseMessage> UploadAsync(HttpClient client, byte[] png, Guid key)
    {
        using var form = new MultipartFormDataContent("banner-fixture-boundary");
        form.Add(new ByteArrayContent(png), "file", "banner.png");
        using var request = new HttpRequestMessage(HttpMethod.Post, "/v1/admin/uploads/banner-image") { Content = form };
        request.Headers.Add("Idempotency-Key", key.ToString());
        return await client.SendAsync(request, Ct);
    }

    private static async Task<HttpResponseMessage> WriteAsync(HttpClient client, HttpMethod method, string path, object payload, Guid? key = null)
    {
        using var request = new HttpRequestMessage(method, path) { Content = JsonContent.Create(payload) };
        request.Headers.Add("Idempotency-Key", (key ?? Ids.New()).ToString());
        return await client.SendAsync(request, Ct);
    }

    private sealed class CityScope(Guid city) : IAdminCityScope
    {
        public Guid City { get; set; } = city;

        public Task<AdminCityScope?> GetAsync(Guid actorUserId, CancellationToken ct)
            => Task.FromResult<AdminCityScope?>(new AdminCityScope(City));
    }

    private sealed class CityNames(Guid city, Guid anotherCity) : IPublicCityNames
    {
        public Task<string?> GetNameAsync(Guid cityId, CancellationToken ct)
            => Task.FromResult(cityId == city ? "Assigned city" : cityId == anotherCity ? "Other city" : null);
    }
}
