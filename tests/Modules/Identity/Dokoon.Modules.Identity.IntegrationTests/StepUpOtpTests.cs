using Dokoon.BuildingBlocks.Infrastructure.IntegrationTests;
using Dokoon.Modules.Identity.Application.RequestOtp;
using Dokoon.Modules.Identity.Contracts;
using Dokoon.Modules.Identity.Domain.Otp;
using Dokoon.Modules.Identity.Domain.Users;
using Dokoon.Modules.Identity.Infrastructure;
using Dokoon.Modules.Identity.Infrastructure.Otp;
using Dokoon.Modules.Identity.Infrastructure.Persistence;
using Dokoon.SharedKernel;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Time.Testing;

namespace Dokoon.Modules.Identity.IntegrationTests;

[Collection(nameof(PostgresCollection))]
public sealed class StepUpOtpTests(PostgresFixture db) : IAsyncLifetime
{
    private const string Code = "4821";
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private readonly FakeTimeProvider _clock = new(new DateTimeOffset(2026, 12, 11, 0, 0, 0, TimeSpan.Zero));
    private ServiceProvider _services = null!;

    public async ValueTask InitializeAsync()
    {
        await using var owner = IdentityDbContext.Create(db.Owner);
        await owner.Database.MigrateAsync(Ct);
        var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings { EnvironmentName = Environments.Development });
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Database:ConnectionString"] = db.App,
            ["Identity:SmsProvider"] = "Fake",
            ["Identity:FixedOtpCode"] = Code,
        });
        builder.Services.AddSingleton<TimeProvider>(_clock);
        builder.Services.AddIdentityInfrastructure(builder.Configuration, builder.Environment);
        _services = builder.Services.BuildServiceProvider();
    }

    public async ValueTask DisposeAsync()
    {
        if (_services is not null) await _services.DisposeAsync();
    }

    [Fact]
    public async Task Correct_code_is_single_use()
    {
        var user = await IssueAsync(OtpPurpose.ShebaChange);

        (await ConfirmAsync(user, OtpPurpose.ShebaChange, Code)).IsSuccess.ShouldBeTrue();
        (await ConfirmAsync(user, OtpPurpose.ShebaChange, Code)).Error.Code.ShouldBe("OTP_INVALID");
    }

    [Fact]
    public async Task Five_wrong_codes_lock_the_challenge()
    {
        var user = await IssueAsync(OtpPurpose.ShebaChange);

        for (var attempt = 0; attempt < 5; attempt++)
        {
            (await ConfirmAsync(user, OtpPurpose.ShebaChange, "9999")).IsFailure.ShouldBeTrue();
        }

        (await ConfirmAsync(user, OtpPurpose.ShebaChange, Code)).Error.Code.ShouldBe("OTP_TOO_MANY_ATTEMPTS");
    }

    [Fact]
    public async Task Code_expires_after_two_minutes()
    {
        var user = await IssueAsync(OtpPurpose.ShebaChange);
        _clock.Advance(TimeSpan.FromMinutes(2));

        (await ConfirmAsync(user, OtpPurpose.ShebaChange, Code)).Error.Code.ShouldBe("OTP_EXPIRED");
    }

    [Fact]
    public async Task A_sign_in_challenge_cannot_confirm_a_sheba_change()
    {
        var user = await IssueAsync(OtpPurpose.SignIn);

        (await ConfirmAsync(user, OtpPurpose.ShebaChange, Code)).Error.Code.ShouldBe("OTP_INVALID");
    }

    [Fact]
    public async Task A_fresh_sign_in_challenge_does_not_cool_down_sheba_change()
    {
        var user = await IssueAsync(OtpPurpose.SignIn);

        (await RequestAsync(user)).IsSuccess.ShouldBeTrue();
    }

    [Fact]
    public async Task A_second_sheba_change_challenge_has_its_own_resend_cooldown()
    {
        var user = await IssueAsync(OtpPurpose.ShebaChange);
        _clock.Advance(OtpPolicy.ResendAfter - TimeSpan.FromSeconds(1));

        (await RequestAsync(user)).Error.Code.ShouldBe("RATE_LIMITED");

        _clock.Advance(TimeSpan.FromSeconds(1));
        (await RequestAsync(user)).IsSuccess.ShouldBeTrue();
    }

    [Theory]
    [InlineData("phone", OtpPolicy.MaxPerPhone)]
    [InlineData("ip", OtpPolicy.MaxPerIp)]
    [InlineData("device", OtpPolicy.MaxPerDevice)]
    public async Task The_hourly_budget_counts_sign_in_and_step_up_together(string dimension, int limit)
    {
        var user = await NewUserAsync();
        var ip = dimension == "ip" ? FormattableString.Invariant($"192.0.2.{Random.Shared.Next(1, 255)}") : null;
        var device = dimension == "device" ? Ids.New().ToString() : null;

        // Sign-in uses all but one slot in the chosen budget. Other budgets remain clear.
        for (var i = 0; i < limit - 1; i++)
        {
            var phone = dimension == "phone" ? user.Phone : NewPhone();
            await SaveSignInAsync(phone, ip, device, _clock.GetUtcNow() - OtpPolicy.ResendAfter);
        }

        (await RequestAsync(user.Id, ip, device)).IsSuccess.ShouldBeTrue();
        _clock.Advance(OtpPolicy.ResendAfter);

        (await RequestAsync(user.Id, ip, device)).Error.Code.ShouldBe("RATE_LIMITED");
        (await RequestSignInAsync(user.Phone, ip, device)).Error.Code.ShouldBe("RATE_LIMITED");
    }

    private async Task<Guid> IssueAsync(OtpPurpose purpose)
    {
        var user = await NewUserAsync();
        if (purpose == OtpPurpose.SignIn)
        {
            (await RequestSignInAsync(user.Phone)).IsSuccess.ShouldBeTrue();
        }
        else
        {
            (await RequestAsync(user.Id)).IsSuccess.ShouldBeTrue();
        }

        return user.Id;
    }

    private async Task<(Guid Id, PhoneNumber Phone)> NewUserAsync()
    {
        await using var scope = _services.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        var phone = NewPhone();
        var user = User.Register(phone, _clock.GetUtcNow());
        context.Users.Add(user);
        await context.SaveChangesAsync(Ct);
        return (user.Id, phone);
    }

    private async Task SaveSignInAsync(PhoneNumber phone, string? ip, string? device, DateTimeOffset now)
    {
        await using var scope = _services.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        var hasher = scope.ServiceProvider.GetRequiredService<IOtpHasher>();
        context.OtpChallenges.Add(OtpChallenge.Issue(phone, hasher.Hash(Code), ip, device, now));
        await context.SaveChangesAsync(Ct);
    }

    private static PhoneNumber NewPhone()
        => PhoneNumber.Create(FormattableString.Invariant($"0912{Random.Shared.Next(10_000_000):D7}")).Value;

    private async Task<Result<OtpRequested>> RequestSignInAsync(PhoneNumber phone, string? ip = null, string? device = null)
    {
        await using var scope = _services.CreateAsyncScope();
        var context = scope.ServiceProvider.GetRequiredService<IdentityDbContext>();
        var handler = ActivatorUtilities.CreateInstance<RequestOtpCommandHandler>(scope.ServiceProvider);
        await using var transaction = await context.Database.BeginTransactionAsync(Ct);
        var result = await handler.Handle(new RequestOtpCommand(phone.Value, ip, device), Ct);
        if (result.IsSuccess)
        {
            await context.SaveChangesAsync(Ct);
            await transaction.CommitAsync(Ct);
        }
        return result;
    }

    private async Task<Result<StepUpChallenge>> RequestAsync(Guid userId, string? ip = null, string? device = null)
    {
        await using var scope = _services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<IStepUpOtp>()
            .RequestAsync(userId, OtpPurpose.ShebaChange, ip, device, Ct);
    }

    private async Task<Result> ConfirmAsync(Guid user, OtpPurpose purpose, string code)
    {
        await using var scope = _services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<IStepUpOtp>().ConfirmAsync(user, purpose, code, Ct);
    }
}
