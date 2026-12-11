using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Dokoon.Modules.Content.Domain;
using Dokoon.Modules.Content.Infrastructure.Persistence;
using Dokoon.Modules.Identity.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Dokoon.Api.IntegrationTests.Onboarding;

public sealed class OnboardingTestData(ApiStackFixture fx)
{
    public const string ValidSheba = "IR890000000000000012344567";
    public const string MaskedSheba = "IR89 **** **** **** **** 4567";

    public async Task<Guid> DocTypeAsync(PartnerAudience audience, string key, bool required, DocTypeStage stage, CancellationToken ct)
    {
        await using var context = ContentDbContext.Create(fx.AppConnection);
        var type = DocType.Create(audience, key, null, required, ["image/png"], 5, 0, key, stage);
        context.DocTypes.Add(type);
        await context.SaveChangesAsync(ct);
        return type.Id;
    }

    public async Task<(HttpClient Client, JsonElement Body)> RestaurantSignInAsync(string phone, CancellationToken ct)
    {
        var client = fx.Api.Client();
        using var requested = await client.PostAsJsonAsync("/v1/r/auth/otp/request", new { phone }, ct);
        requested.StatusCode.ShouldBe(HttpStatusCode.OK);
        using var signedIn = await client.PostAsJsonAsync("/v1/r/auth/otp/verify", new { phone, code = ApiStackFixture.Code }, ct);
        signedIn.StatusCode.ShouldBe(HttpStatusCode.OK);
        var body = await signedIn.Content.ReadFromJsonAsync<JsonElement>(ct);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", body.GetProperty("accessToken").GetString());
        return (client, body);
    }

    public async Task ResetOtpResendWindowAsync(string phone, CancellationToken ct)
    {
        await using var context = IdentityDbContext.Create(fx.AppConnection);
        await context.OtpChallenges.Where(challenge => challenge.Phone == phone && challenge.ConsumedAt != null).ExecuteDeleteAsync(ct);
    }

    public static MultipartFormDataContent Photo(string name = "small.png")
    {
        var bytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "MediaFixtures", name));
        var content = new ByteArrayContent(bytes);
        content.Headers.ContentType = new MediaTypeHeaderValue("image/png");
        return new MultipartFormDataContent { { content, "file", "document.png" } };
    }

    public static async Task<Guid> UploadAsync(HttpClient client, CancellationToken ct)
    {
        using var photo = Photo();
        using var response = await client.PostAsync("/v1/uploads", photo, ct);
        response.StatusCode.ShouldBe(HttpStatusCode.Created);
        return (await response.Content.ReadFromJsonAsync<JsonElement>(ct)).GetProperty("id").GetGuid();
    }

    public static object Registration(double lat, double lng, string sheba = ValidSheba, object[]? docs = null)
        => new { name = "Test Kitchen", address = "12 Test Street", lat, lng, sheba, allowCash = true, docs = docs ?? [] };

    public static async Task<JsonElement> JsonAsync(HttpResponseMessage response, HttpStatusCode status, CancellationToken ct)
    {
        response.StatusCode.ShouldBe(status);
        var content = await response.Content.ReadAsStringAsync(ct);
        content.ShouldNotContain(ValidSheba);
        return JsonSerializer.Deserialize<JsonElement>(content);
    }
}
