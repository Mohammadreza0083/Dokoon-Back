using System.Text.Json;
using Dokoon.BuildingBlocks.Application.Events;
using Dokoon.BuildingBlocks.Infrastructure.IntegrationTests;
using Dokoon.BuildingBlocks.Infrastructure.Outbox;
using Dokoon.BuildingBlocks.Infrastructure.Persistence;
using Dokoon.Modules.Identity.Application.Abstractions;
using Dokoon.Modules.Identity.Application.RequestOtp;
using Dokoon.Modules.Identity.Contracts;
using Dokoon.Modules.Identity.Domain.Otp;
using Dokoon.Modules.Identity.Domain.Sessions;
using Dokoon.Modules.Identity.Infrastructure;
using Dokoon.Modules.Identity.Infrastructure.Maintenance;
using Dokoon.Modules.Identity.Infrastructure.Otp;
using Dokoon.Modules.Identity.Infrastructure.Persistence;
using Dokoon.Modules.Identity.Infrastructure.Sessions;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;

namespace Dokoon.Modules.Identity.IntegrationTests;

/// <summary>E3 T5 (B-11): the OTP SMS goes through the outbox; old OTP and session rows are cleaned up.</summary>
[Collection(nameof(PostgresCollection))]
public sealed class OtpOutboxAndCleanupTests(PostgresFixture db) : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private readonly DataProtectionOtpCodeProtector _protector = new(new EphemeralDataProtectionProvider(), TimeProvider.System);

    public async ValueTask InitializeAsync()
    {
        await using var owner = IdentityDbContext.Create(db.Owner);
        await owner.Database.MigrateAsync(Ct);
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private sealed class RetryProbe(string recipient) : ISmsSender
    {
        private int _attempts;
        public TaskCompletionSource Delivery { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public int Attempts => Volatile.Read(ref _attempts);

        public Task SendOtpAsync(PhoneNumber phone, string code, CancellationToken ct)
        {
            if (phone.Value != recipient) return Task.CompletedTask;
            if (Interlocked.Increment(ref _attempts) == 1) throw new SmsDeliveryException("TestProvider", 503);
            Delivery.TrySetResult();
            return Task.CompletedTask;
        }
    }

    [Fact]
    public async Task Hangfire_retries_a_failed_otp_delivery()
    {
        await OtpSmsJobStorage.InstallAsync(db.Owner, Ct);
        var phone = NewPhone();
        var probe = new RetryProbe(phone);
        var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings { EnvironmentName = "Development" });
        builder.Configuration["Database:ConnectionString"] = db.App;
        builder.Configuration["Identity:TokenHashKey"] = Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32));
        builder.Services.AddSingleton(TimeProvider.System);
        builder.Services.AddIdentityInfrastructure(builder.Configuration, builder.Environment);
        builder.Services.RemoveAll<IIntegrationEventConsumer<SubjectSuspended>>();
        builder.Services.RemoveAll<IIntegrationEventConsumer<SubjectReinstated>>();
        builder.Services.AddSingleton<IOtpCodeProtector>(_protector);
        builder.Services.AddSingleton<ISmsSender>(probe);
        using var host = builder.Build();

        var (_, result) = await RequestAsync(phone, commit: true);
        result.IsSuccess.ShouldBeTrue();

        var message = (await OutboxFor(phone)).ShouldHaveSingleItem();
        await host.StartAsync(Ct);
        await probe.Delivery.Task.WaitAsync(TimeSpan.FromSeconds(40), Ct);
        probe.Attempts.ShouldBe(2);
        await host.StopAsync(Ct);

        await using var read = IdentityDbContext.Create(db.App);
        (await read.Set<OutboxMessage>().Where(row => row.Id == message.Id).Select(row => row.Payload).SingleAsync(Ct)).ShouldBe("{}");
    }

    private sealed class Factory(string connection) : IDbContextFactory<IdentityDbContext>
    {
        public IdentityDbContext CreateDbContext() => IdentityDbContext.Create(connection);
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private static string NewPhone() => "0915" + Random.Shared.Next(0, 9_999_999).ToString("D7", System.Globalization.CultureInfo.InvariantCulture);

    private async Task<(FakeSmsSender Sms, Result<OtpRequested> Result)> RequestAsync(string phone, bool commit)
    {
        var sms = new FakeSmsSender();
        await using var context = IdentityDbContext.Create(db.App);
        var unitOfWork = new EfUnitOfWork<IdentityDbContext>(context);
        var handler = new RequestOtpCommandHandler(
            new OtpChallengeRepository(context), new FixedOtpCodeGenerator("4821"), new OtpHasher(), _protector, new UserRepository(context), TimeProvider.System);

        await unitOfWork.BeginAsync(Ct);
        var result = await handler.Handle(new RequestOtpCommand(phone, null, null), Ct);
        if (commit) { await unitOfWork.CommitAsync(Ct); } else { await unitOfWork.RollbackAsync(Ct); }
        return (sms, result);
    }

    private async Task<List<OutboxMessage>> OutboxFor(string phone)
    {
        await using var read = IdentityDbContext.Create(db.App);
        return (await read.Set<OutboxMessage>().Where(m => m.Type.Contains(nameof(OtpSmsRequested))).ToListAsync(Ct))
            .Where(m => m.Payload.Contains(phone, StringComparison.Ordinal)).ToList();
    }

    [Fact]
    public async Task Otp_sms_is_sent_only_after_commit()
    {
        var phone = NewPhone();

        var (sms, result) = await RequestAsync(phone, commit: true);

        result.IsSuccess.ShouldBeTrue();
        sms.Sent.ShouldBeEmpty();
        var message = (await OutboxFor(phone)).ShouldHaveSingleItem();

        var delivered = new FakeSmsSender();
        var e = JsonSerializer.Deserialize<OtpSmsRequested>(message.Payload)!;
        await new OtpSmsConsumer(delivered, _protector, NullLogger<OtpSmsConsumer>.Instance).HandleAsync(e, Ct);
        delivered.Sent.ShouldBe([(phone, "4821")]);
    }

    [Fact]
    public async Task Rolled_back_request_sends_no_sms()
    {
        var phone = NewPhone();

        var (sms, _) = await RequestAsync(phone, commit: false);

        sms.Sent.ShouldBeEmpty();
        (await OutboxFor(phone)).ShouldBeEmpty();
    }

    [Fact]
    public async Task Outbox_payload_has_no_plain_code()
    {
        var phone = NewPhone();

        await RequestAsync(phone, commit: true);

        var message = (await OutboxFor(phone)).ShouldHaveSingleItem();
        var e = JsonSerializer.Deserialize<OtpSmsRequested>(message.Payload)!;
        e.ProtectedCode.ShouldNotBe("4821");
        message.Payload.ShouldNotContain("\"4821\"");
        _protector.Unprotect(e.ProtectedCode).ShouldBe("4821");
    }

    [Fact]
    public async Task Cleanup_removes_only_old_rows()
    {
        var now = DateTimeOffset.UtcNow;
        var phone = PhoneNumber.Create(NewPhone()).Value;
        var user = Guid.NewGuid();
        var oldOtp = OtpChallenge.Issue(phone, "h", null, null, now.AddDays(-2));
        var recentOtp = OtpChallenge.Issue(phone, "h", null, null, now.AddHours(-23));
        var expiredLongAgo = Session.Start(user, Audience.Admin, "a1" + Guid.NewGuid().ToString("N"), "r1" + Guid.NewGuid().ToString("N"), null, now.AddDays(-40));
        var revokedLongAgo = Session.Start(user, Audience.Customer, "a2" + Guid.NewGuid().ToString("N"), "r2" + Guid.NewGuid().ToString("N"), null, now.AddDays(-35));
        revokedLongAgo.Revoke("logout", now.AddDays(-31));
        var revokedRecently = Session.Start(user, Audience.Customer, "a3" + Guid.NewGuid().ToString("N"), "r3" + Guid.NewGuid().ToString("N"), null, now.AddDays(-35));
        revokedRecently.Revoke("logout", now.AddDays(-2));
        var live = Session.Start(user, Audience.Customer, "a4" + Guid.NewGuid().ToString("N"), "r4" + Guid.NewGuid().ToString("N"), null, now.AddDays(-1));
        await using (var ctx = IdentityDbContext.Create(db.App))
        {
            ctx.OtpChallenges.AddRange(oldOtp, recentOtp);
            ctx.Sessions.AddRange(expiredLongAgo, revokedLongAgo, revokedRecently, live);
            await ctx.SaveChangesAsync(Ct);
        }

        var cleanup = new IdentityCleanup(new Factory(db.App), new FixedClock(now), NullLogger<IdentityCleanup>.Instance);
        var result = await cleanup.RunOnceAsync(Ct);

        result.OtpChallenges.ShouldBeGreaterThanOrEqualTo(1);
        result.Sessions.ShouldBeGreaterThanOrEqualTo(2);
        await using var read = IdentityDbContext.Create(db.App);
        (await read.OtpChallenges.AnyAsync(c => c.Id == oldOtp.Id, Ct)).ShouldBeFalse();
        (await read.OtpChallenges.AnyAsync(c => c.Id == recentOtp.Id, Ct)).ShouldBeTrue();
        (await read.Sessions.AnyAsync(s => s.Id == expiredLongAgo.Id, Ct)).ShouldBeFalse();
        (await read.Sessions.AnyAsync(s => s.Id == revokedLongAgo.Id, Ct)).ShouldBeFalse();
        (await read.Sessions.AnyAsync(s => s.Id == revokedRecently.Id, Ct)).ShouldBeTrue();
        (await read.Sessions.AnyAsync(s => s.Id == live.Id, Ct)).ShouldBeTrue();
    }
}
