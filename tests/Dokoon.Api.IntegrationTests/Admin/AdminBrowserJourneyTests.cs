using System.Diagnostics;
using System.Net;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using Dokoon.Modules.Identity.Domain.Admins;
using Dokoon.Modules.Identity.Domain.Otp;
using Dokoon.Modules.Identity.Infrastructure.Admins;
using Dokoon.Modules.Identity.Infrastructure.Persistence;
using Dokoon.SharedKernel;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;

namespace Dokoon.Api.IntegrationTests.Admin;

public sealed class AdminBrowserJourneyTests(ApiStackFixture fixture) : IClassFixture<ApiStackFixture>
{
    public static bool BrowserEnabled => !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("DOKOON_ADMIN_BROWSER_ROOT"));

    [Fact(SkipUnless = nameof(BrowserEnabled), Skip = "Set DOKOON_ADMIN_BROWSER_ROOT to the built frontend checkout to run the real browser journey.")]
    public async Task Admin_panel_signs_in_reads_and_signs_out_against_the_real_api()
    {
        var ct = TestContext.Current.CancellationToken;
        var frontend = Path.GetFullPath(Environment.GetEnvironmentVariable("DOKOON_ADMIN_BROWSER_ROOT")!);
        var dist = Path.Combine(frontend, Environment.GetEnvironmentVariable("DOKOON_ADMIN_BROWSER_DIST") ?? "dist-admin");
        File.Exists(Path.Combine(dist, "admin.html")).ShouldBeTrue("Build the admin app in production mode first.");

        var phone = ApiStackFixture.NewPhone();
        var password = Ids.New().ToString("N");
        var adminId = await SeedAdminAsync(phone, password, ct);
        var assignment = $"AdminPanel:Assignments:{adminId:D}";
        using var files = new PhysicalFileProvider(dist);
        await using var api = fixture.CreatePaymentApi(new Dictionary<string, string?>
        {
            [$"{assignment}:Role"] = "super",
            [$"{assignment}:Name"] = "Fixture Admin",
            [$"{assignment}:Email"] = "browser-admin@example.invalid",
        }, services => services.AddSingleton<IStartupFilter>(new AdminAssets(files)));

        using var key = RSA.Create(2048);
        var certificateRequest = new CertificateRequest("CN=localhost", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        var names = new SubjectAlternativeNameBuilder();
        names.AddIpAddress(IPAddress.Loopback);
        certificateRequest.CertificateExtensions.Add(names.Build());
        var now = TimeProvider.System.GetUtcNow();
        using var generatedCertificate = certificateRequest.CreateSelfSigned(now.AddMinutes(-1), now.AddHours(1));
        using var certificate = X509CertificateLoader.LoadPkcs12(generatedCertificate.Export(X509ContentType.Pfx), null);
        api.UseKestrel(options => options.Listen(IPAddress.Loopback, 0, listen => listen.UseHttps(certificate)));
        api.StartServer();
        var services = api.Services;
        var address = services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.Single();
        services.GetRequiredService<IConfiguration>()["Cors:AllowedOrigins:4"] = address;
        using var transport = new HttpClientHandler
        {
            UseProxy = false,
            ServerCertificateCustomValidationCallback = (_, peer, _, _) => peer?.Thumbprint == certificate.Thumbprint,
        };
        using var probe = new HttpClient(transport);
        probe.DefaultRequestHeaders.Accept.ParseAdd("text/html");
        using var home = await probe.GetAsync(address, ct);
        home.StatusCode.ShouldBe(HttpStatusCode.OK);

        var start = new ProcessStartInfo("node")
        {
            WorkingDirectory = frontend,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        start.ArgumentList.Add(Path.Combine(AppContext.BaseDirectory, "admin-browser-journey.mjs"));
        start.Environment["DOKOON_E2E_ORIGIN"] = address;
        start.Environment["DOKOON_E2E_PHONE"] = phone;
        start.Environment["DOKOON_E2E_PASSWORD"] = password;
        start.Environment["DOKOON_E2E_OTP"] = ApiStackFixture.Code.PadLeft(OtpPolicy.AdminWebCodeLength, '0');
        using var browser = Process.Start(start) ?? throw new InvalidOperationException("Could not start the browser driver.");
        var output = browser.StandardOutput.ReadToEndAsync(ct);
        var errors = browser.StandardError.ReadToEndAsync(ct);
        await browser.WaitForExitAsync(ct);
        browser.ExitCode.ShouldBe(0, $"Browser output: {await output}\n{await errors}");
    }

    private async Task<Guid> SeedAdminAsync(string phone, string password, CancellationToken ct)
    {
        var now = TimeProvider.System.GetUtcNow();
        var actor = AdminUser.Create(PhoneNumber.Create(phone).Value, [AdminPermissions.UsersView, AdminPermissions.OrdersView], null, now).Value;
        actor.SetPasswordHash(new Pbkdf2PasswordHasher().Hash(password), now);
        await using var db = IdentityDbContext.Create(fixture.AppConnection);
        db.AdminUsers.Add(actor);
        await db.SaveChangesAsync(ct);
        return actor.Id;
    }

    private sealed class AdminAssets(IFileProvider files) : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            app.Use((context, forward) =>
            {
                if (context.Request.Path.StartsWithSegments("/api", out var path))
                {
                    context.Request.Path = path;
                }
                else if (HttpMethods.IsGet(context.Request.Method) &&
                    context.Request.Headers.Accept.ToString().Contains("text/html", StringComparison.Ordinal))
                {
                    context.Request.Path = "/admin.html";
                }

                return forward(context);
            });
            app.UseStaticFiles(new StaticFileOptions { FileProvider = files });
            next(app);
        };
    }
}
