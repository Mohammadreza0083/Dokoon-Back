using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Dokoon.BuildingBlocks.Application.Security;
using Dokoon.Modules.Catalog.Application.Photos;
using Dokoon.Modules.Catalog.Domain.Menu;
using Dokoon.Modules.Catalog.Infrastructure.Persistence;
using Dokoon.SharedKernel;
using Mediator;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Dokoon.Api.IntegrationTests.Catalog;

/// <summary>
/// E4 T6 (B-26): the panel submits a food photo (202, pending); an admin with catalog.photos.review approves
/// it (public WebP sizes, customers see the 640 one) or rejects it with a reason.
/// </summary>
public sealed class FoodPhotoTests(ApiStackFixture fx) : IClassFixture<ApiStackFixture>
{
    private readonly CatalogTestData _data = new(fx);
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static MultipartFormDataContent Png()
    {
        var file = new ByteArrayContent(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "MediaFixtures", "small.png")));
        file.Headers.ContentType = new MediaTypeHeaderValue("image/png");
        return new MultipartFormDataContent { { file, "file", "a.png" } };
    }

    private static async Task<Guid> UploadAsync(HttpClient client)
    {
        var res = await client.PostAsync("/v1/uploads", Png(), Ct);
        res.StatusCode.ShouldBe(HttpStatusCode.Created);
        return Guid.Parse((await CatalogTestData.Json(res, Ct)).GetProperty("id").GetString()!);
    }

    private async Task<(HttpClient Client, Guid ManagerId, Food Food)> FoodAsync()
    {
        var city = await _data.CityAsync(Ct);
        var phone = ApiStackFixture.NewPhone();
        var client = await fx.SignedInAsync("restaurant", phone);
        var manager = await _data.UserIdOfAsync(phone, Ct);
        var r = await _data.RestaurantAsync(city, Ct, manager: manager);
        var category = await _data.CategoryAsync(r.Id, "Main", 1, Ct);
        return (client, manager, await _data.FoodAsync(r.Id, category.Id, "Pizza", 200_000, Ct));
    }

    private async Task<Food> ReloadAsync(Guid id)
    {
        await using var context = CatalogDbContext.Create(fx.AppConnection);
        return await context.Foods.AsNoTracking().SingleAsync(f => f.Id == id, Ct);
    }

    // ----- submit

    [Fact]
    public async Task Submitting_a_photo_is_202_and_pending()
    {
        var (client, _, food) = await FoodAsync();
        var upload = await UploadAsync(client);

        (await client.PutAsJsonAsync($"/v1/r/foods/{food.Id}/photo", new { uploadId = upload }, Ct)).StatusCode.ShouldBe(HttpStatusCode.Accepted);

        var panel = (await CatalogTestData.Json(await client.GetAsync("/v1/r/menu", Ct), Ct)).GetProperty("foods")[0];
        panel.GetProperty("photo").GetProperty("status").GetString().ShouldBe("pending");
        (await ReloadAsync(food.Id)).PendingPhotoUploadId.ShouldBe(upload);
    }

    [Fact]
    public async Task Someone_elses_upload_is_422_upload_unknown()
    {
        var (client, _, food) = await FoodAsync();
        var stranger = await UploadAsync(await fx.SignedInAsync());

        var res = await client.PutAsJsonAsync($"/v1/r/foods/{food.Id}/photo", new { uploadId = stranger }, Ct);

        res.StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
        (await CatalogTestData.Json(res, Ct)).GetProperty("code").GetString().ShouldBe("UPLOAD_UNKNOWN");
        (await ReloadAsync(food.Id)).PhotoStatus.ShouldBe(PhotoStatus.None);
    }

    [Fact]
    public async Task An_unknown_upload_is_422_upload_unknown()
    {
        var (client, _, food) = await FoodAsync();

        var res = await client.PutAsJsonAsync($"/v1/r/foods/{food.Id}/photo", new { uploadId = Ids.New() }, Ct);

        (await CatalogTestData.Json(res, Ct)).GetProperty("code").GetString().ShouldBe("UPLOAD_UNKNOWN");
    }

    [Fact]
    public async Task Another_restaurants_food_is_404()
    {
        var (client, _, _) = await FoodAsync();
        var (_, _, theirs) = await FoodAsync();
        var upload = await UploadAsync(client);

        (await client.PutAsJsonAsync($"/v1/r/foods/{theirs.Id}/photo", new { uploadId = upload }, Ct)).StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task The_upload_id_is_required()
    {
        var (client, _, food) = await FoodAsync();

        (await client.PutAsJsonAsync($"/v1/r/foods/{food.Id}/photo", new { }, Ct)).StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
    }

    [Fact]
    public async Task Submitting_needs_a_restaurant_session()
    {
        var (_, _, food) = await FoodAsync();
        var body = JsonContent.Create(new { uploadId = Ids.New() });

        (await fx.Api.Client().PutAsync($"/v1/r/foods/{food.Id}/photo", body, Ct)).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        (await (await fx.SignedInAsync()).PutAsync($"/v1/r/foods/{food.Id}/photo", body, Ct)).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    // ----- review (command only in E4; HTTP in B-52)

    private sealed class Grants(string? permission) : IPermissionChecker
    {
        public Task<bool> HasAsync(Guid userId, string? requested, CancellationToken ct) => Task.FromResult(permission is not null && requested == permission);
    }

    private async Task<Result> ReviewAsync(string? granted, ReviewFoodPhotoCommand command)
    {
        await using var app = fx.Api.WithWebHostBuilder(b => b.ConfigureTestServices(s => s.AddSingleton<IPermissionChecker>(new Grants(granted))));
        using var scope = app.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<ISender>().Send(command, Ct);
    }

    private async Task<(HttpClient Client, Food Food)> PendingAsync()
    {
        var (client, _, food) = await FoodAsync();
        var upload = await UploadAsync(client);
        (await client.PutAsJsonAsync($"/v1/r/foods/{food.Id}/photo", new { uploadId = upload }, Ct)).StatusCode.ShouldBe(HttpStatusCode.Accepted);
        return (client, food);
    }

    [Fact]
    public async Task Review_needs_the_catalog_photos_review_permission()
    {
        var (_, food) = await PendingAsync();

        var result = await ReviewAsync("content.manage", new ReviewFoodPhotoCommand(Ids.New(), food.Id, true, null));

        result.Error.Code.ShouldBe(CommonErrors.Forbidden.Code);
        (await ReloadAsync(food.Id)).PhotoStatus.ShouldBe(PhotoStatus.Pending);
    }

    [Fact]
    public async Task Approving_publishes_a_public_webp_that_customers_see()
    {
        var (client, food) = await PendingAsync();

        (await ReviewAsync(CatalogPermissions.PhotosReview, new ReviewFoodPhotoCommand(Ids.New(), food.Id, true, null))).IsSuccess.ShouldBeTrue();

        var saved = await ReloadAsync(food.Id);
        saved.PhotoStatus.ShouldBe(PhotoStatus.Approved);
        var url = new Uri(saved.PhotoUrl.ShouldNotBeNull());
        url.AbsolutePath.ShouldContain("/public/");
        url.AbsolutePath.ShouldEndWith(".webp");
        url.Query.ShouldBeEmpty();

        var customer = await CatalogTestData.Json(await (await fx.SignedInAsync()).GetAsync($"/v1/foods/{food.Id}", Ct), Ct);
        customer.GetProperty("imageUrl").GetString().ShouldBe(saved.PhotoUrl);
        var panel = (await CatalogTestData.Json(await client.GetAsync("/v1/r/menu", Ct), Ct)).GetProperty("foods")[0].GetProperty("photo");
        panel.GetProperty("status").GetString().ShouldBe("approved");
        panel.GetProperty("url").GetString().ShouldBe(saved.PhotoUrl);
    }

    [Fact]
    public async Task A_pending_photo_is_not_shown_to_customers()
    {
        var (_, food) = await PendingAsync();

        var customer = await CatalogTestData.Json(await (await fx.SignedInAsync()).GetAsync($"/v1/foods/{food.Id}", Ct), Ct);

        (!customer.TryGetProperty("imageUrl", out var url) || url.ValueKind == JsonValueKind.Null).ShouldBeTrue();
    }

    [Fact]
    public async Task Rejecting_stores_the_reason_for_the_panel()
    {
        var (client, food) = await PendingAsync();

        (await ReviewAsync(CatalogPermissions.PhotosReview, new ReviewFoodPhotoCommand(Ids.New(), food.Id, false, "blurry"))).IsSuccess.ShouldBeTrue();

        var photo = (await CatalogTestData.Json(await client.GetAsync("/v1/r/menu", Ct), Ct)).GetProperty("foods")[0].GetProperty("photo");
        photo.GetProperty("status").GetString().ShouldBe("rejected");
        photo.GetProperty("rejectReason").GetString().ShouldBe("blurry");
    }

    [Fact]
    public async Task Rejecting_without_a_reason_is_a_validation_failure()
    {
        var (_, food) = await PendingAsync();

        (await ReviewAsync(CatalogPermissions.PhotosReview, new ReviewFoodPhotoCommand(Ids.New(), food.Id, false, " "))).IsFailure.ShouldBeTrue();
        (await ReloadAsync(food.Id)).PhotoStatus.ShouldBe(PhotoStatus.Pending);
    }

    [Fact]
    public async Task Reviewing_with_nothing_pending_is_photo_not_pending()
    {
        var (_, _, food) = await FoodAsync();

        (await ReviewAsync(CatalogPermissions.PhotosReview, new ReviewFoodPhotoCommand(Ids.New(), food.Id, true, null))).Error.Code.ShouldBe("PHOTO_NOT_PENDING");
    }

    [Fact]
    public async Task Reviewing_an_unknown_food_is_not_found()
        => (await ReviewAsync(CatalogPermissions.PhotosReview, new ReviewFoodPhotoCommand(Ids.New(), Ids.New(), true, null)))
            .Error.Kind.ShouldBe(ErrorKind.NotFound);
}
