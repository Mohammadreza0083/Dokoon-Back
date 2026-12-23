using System.Collections.Concurrent;
using System.Net;
using System.Text.Json;
using Dokoon.BuildingBlocks.Application.Events;
using Dokoon.BuildingBlocks.Infrastructure.Outbox;
using Dokoon.Modules.Identity.Application.Abstractions;
using Dokoon.Modules.Identity.Contracts;
using Dokoon.Modules.Identity.Domain.Otp;
using Dokoon.Modules.Identity.Infrastructure;
using Dokoon.Modules.Identity.Infrastructure.Maintenance;
using Dokoon.Modules.Identity.Infrastructure.Otp;
using Dokoon.Modules.Identity.Infrastructure.Persistence;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Dokoon.Modules.Identity.Tests.Infrastructure;

/// <summary>E3 T5: provider choice, fail-closed options, outbox wiring and the key staying out of logs.</summary>
[Collection("Identity infrastructure registration")]
public sealed class SmsProviderRegistrationTests
{
    private static readonly string TokenKey = Convert.ToBase64String(Enumerable.Range(1, 32).Select(i => (byte)(i * 3)).ToArray()); // synthetic, built at run time
    private static readonly string ProviderKey = "k" + Guid.NewGuid().ToString("N"); // synthetic, built at run time

    private sealed class CapturingLogs : ILoggerProvider
    {
        public ConcurrentQueue<string> Lines { get; } = new();
        public ILogger CreateLogger(string categoryName) => new Logger(this, categoryName);
        public void Dispose() { }

        private sealed class Logger(CapturingLogs owner, string category) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
            public bool IsEnabled(LogLevel logLevel) => true;
            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
                => owner.Lines.Enqueue($"{category}: {formatter(state, exception)} {exception}");
        }
    }

    private static ServiceProvider Build(string environment, Dictionary<string, string?> settings, CapturingLogs? logs = null,
        HttpMessageHandler? handler = null, HttpMessageHandler? fallbackHandler = null)
    {
        var all = new Dictionary<string, string?>
        {
            ["Database:ConnectionString"] = "Host=localhost;Database=dokoon_test;Username=test;Password=test",
            ["Redis:ConnectionString"] = "localhost:6379,abortConnect=false",
            ["Identity:TokenHashKey"] = TokenKey,
        };
        foreach (var (k, v) in settings) all[k] = v;
        var env = Substitute.For<IHostEnvironment>();
        env.EnvironmentName.Returns(environment);

        var services = new ServiceCollection();
        services.AddLogging(b => { b.SetMinimumLevel(LogLevel.Trace); if (logs is not null) b.AddProvider(logs); });
        services.AddSingleton(TimeProvider.System);
        services.AddIdentityInfrastructure(new ConfigurationBuilder().AddInMemoryCollection(all).Build(), env);
        if (handler is not null)
        {
            var clientName = all["Identity:SmsProvider"] == "SmsIr" ? nameof(SmsIrSmsSender) : nameof(KavenegarSmsSender);
            services.AddHttpClient(clientName).ConfigurePrimaryHttpMessageHandler(() => handler);
        }
        if (fallbackHandler is not null)
        {
            services.AddHttpClient(nameof(SmsIrSmsSender)).ConfigurePrimaryHttpMessageHandler(() => fallbackHandler);
        }

        return services.BuildServiceProvider();
    }

    private static Dictionary<string, string?> Kavenegar() => new()
    {
        ["Identity:SmsProvider"] = "Kavenegar",
        ["Identity:Kavenegar:ApiKey"] = ProviderKey,
        ["Identity:Kavenegar:Template"] = "dokoon-verify",
    };

    private static Dictionary<string, string?> SmsIr() => new()
    {
        ["Identity:SmsProvider"] = "SmsIr",
        ["Identity:SmsIr:ApiKey"] = ProviderKey,
        ["Identity:SmsIr:TemplateId"] = "123456",
    };

    private static OptionsValidationException? Validate(ServiceProvider sp)
    {
        try { _ = sp.GetRequiredService<IOptions<IdentityOptions>>().Value; return null; }
        catch (OptionsValidationException e) { return e; }
    }

    [Fact]
    public void Production_accepts_sms_ir_with_its_key_and_template()
    {
        using var sp = Build("Production", SmsIr());

        Validate(sp).ShouldBeNull();
        sp.GetRequiredService<ISmsSender>().ShouldBeOfType<SmsIrSmsSender>();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("Abc123+/xyz")]
    public async Task Kavenegar_only_sends_token2_when_configured_and_escapes_query_characters(string? hash)
    {
        var settings = Kavenegar();
        settings["Identity:Sms:AndroidAppHash"] = hash;
        var handler = new StubHandler(HttpStatusCode.OK, """{"return":{"status":200}}""");
        await using var sp = Build("Production", settings, handler: handler);

        await sp.GetRequiredService<ISmsSender>().SendOtpAsync(
            PhoneNumber.Create("09121234567").Value, "0123", TestContext.Current.CancellationToken);

        var query = handler.Requests.ShouldHaveSingleItem().Request.RequestUri!.Query;
        query.ShouldContain("&token=0123&");
        if (string.IsNullOrEmpty(hash)) query.ShouldNotContain("token2=");
        else query.ShouldContain("&token2=Abc123%2B%2Fxyz");
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData("", null)]
    [InlineData("Abc123+/xyz", null)]
    [InlineData("Abc123+/xyz", "ANDROIDHASH")]
    public async Task Sms_ir_sends_the_named_hash_as_json_only_when_configured(string? hash, string? parameterName)
    {
        var settings = SmsIr();
        settings["Identity:Sms:AndroidAppHash"] = hash;
        if (parameterName is not null) settings["Identity:SmsIr:AppHashParameterName"] = parameterName;
        var handler = new StubHandler(HttpStatusCode.OK, """{"status":1}""");
        await using var sp = Build("Production", settings, handler: handler);

        await sp.GetRequiredService<ISmsSender>().SendOtpAsync(
            PhoneNumber.Create("09121234567").Value, "0123", TestContext.Current.CancellationToken);

        var (request, body) = handler.Requests.ShouldHaveSingleItem();
        request.RequestUri!.Query.ShouldBeEmpty();
        using var json = JsonDocument.Parse(body!);
        var parameters = json.RootElement.GetProperty("parameters").EnumerateArray()
            .ToDictionary(parameter => parameter.GetProperty("name").GetString()!, parameter => parameter.GetProperty("value").GetString());
        parameters["CODE"].ShouldBe("0123");
        parameters.Count.ShouldBe(string.IsNullOrEmpty(hash) ? 1 : 2);
        if (!string.IsNullOrEmpty(hash)) parameters[parameterName ?? "APPHASH"].ShouldBe(hash);
    }

    [Theory]
    [InlineData("Identity:Kavenegar:ApiKey")]
    [InlineData("Identity:Kavenegar:Template")]
    public void Kavenegar_without_its_key_or_template_fails_closed(string missing)
    {
        var settings = Kavenegar();
        settings[missing] = null;
        using var sp = Build("Production", settings);

        var error = Validate(sp).ShouldNotBeNull();
        error.Message.ShouldNotContain(ProviderKey);
    }

    [Fact]
    public void Sms_ir_without_a_template_fails_closed()
    {
        var settings = SmsIr();
        settings["Identity:SmsIr:TemplateId"] = null;
        using var sp = Build("Production", settings);

        Validate(sp).ShouldNotBeNull();
    }

    [Fact]
    public void Kavenegar_first_and_sms_ir_second_builds_a_fallback_sender()
    {
        using var sp = Build("Production", TransactionalFallbackSettings());

        Validate(sp).ShouldBeNull();
        sp.GetRequiredService<ISmsSender>().ShouldBeOfType<FallbackSmsSender>();
    }

    private static Dictionary<string, string?> TransactionalFallbackSettings()
    {
        var settings = Kavenegar();
        settings["Identity:SmsFallbackProvider"] = "SmsIr";
        settings["Identity:SmsIr:ApiKey"] = ProviderKey;
        settings["Identity:SmsIr:TemplateId"] = "123456";
        return settings;
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, false)]
    [InlineData(false, true)]
    public async Task Transactional_sms_uses_the_fallback_only_on_primary_failure(bool primarySucceeds, bool fallbackFails)
    {
        var ct = TestContext.Current.CancellationToken;
        var primary = new StubHandler(HttpStatusCode.OK, primarySucceeds ? """{"return":{"status":200}}""" : """{"return":{"status":418}}""");
        var fallback = new StubHandler(HttpStatusCode.OK, fallbackFails ? """{"status":101}""" : """{"status":1}""");
        await using var sp = Build("Production", TransactionalFallbackSettings(), handler: primary, fallbackHandler: fallback);

        var sender = sp.GetRequiredService<ITransactionalSms>();
        Task Send() => sender.SendAsync("09121234567", "654321", ["order & total"], ct);

        if (fallbackFails)
        {
            var error = await Should.ThrowAsync<SmsDeliveryException>(Send);
            (error.Provider, error.Status).ShouldBe((SmsIrSmsSender.Name, (int?)101));
        }
        else
        {
            await Send();
        }

        primary.Requests.ShouldHaveSingleItem();
        fallback.Requests.Count.ShouldBe(primarySucceeds ? 0 : 1);
        if (!primarySucceeds)
        {
            using var payload = JsonDocument.Parse(fallback.Requests.Single().Body!);
            payload.RootElement.GetProperty("templateId").GetInt32().ShouldBe(654321);
            payload.RootElement.GetProperty("parameters")[0].GetProperty("value").GetString().ShouldBe("order & total");
        }
    }

    [Fact]
    public async Task Transactional_sms_gives_pre_cancelled_callers_cancellation_before_input_validation()
    {
        using var cancelled = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        cancelled.Cancel();
        var primary = new StubHandler(HttpStatusCode.OK, """{"return":{"status":200}}""");
        await using var sp = Build("Production", Kavenegar(), handler: primary);

        var sender = sp.GetRequiredService<ITransactionalSms>();
        await Should.ThrowAsync<OperationCanceledException>(() =>
            sender.SendAsync("invalid", "654321", ["test"], cancelled.Token));

        primary.Requests.ShouldBeEmpty();
    }

    [Fact]
    public async Task Transactional_sms_does_not_fall_back_when_the_caller_cancels_during_delivery()
    {
        using var caller = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        var primary = new CallbackHandler(ct =>
        {
            caller.Cancel();
            ct.ThrowIfCancellationRequested();
            return new HttpResponseMessage(HttpStatusCode.OK);
        });
        var fallback = new StubHandler(HttpStatusCode.OK, """{"status":1}""");
        await using var sp = Build("Production", TransactionalFallbackSettings(), handler: primary, fallbackHandler: fallback);

        var sender = sp.GetRequiredService<ITransactionalSms>();
        await Should.ThrowAsync<OperationCanceledException>(() =>
            sender.SendAsync("09121234567", "654321", ["test"], caller.Token));

        fallback.Requests.ShouldBeEmpty();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Transactional_sms_falls_back_on_transport_failure_or_provider_timeout(bool timeout)
    {
        Exception failure = timeout
            ? new TaskCanceledException("Provider timed out.")
            : new HttpRequestException("Transport failed.");
        var primary = new CallbackHandler(_ => throw failure);
        var fallback = new StubHandler(HttpStatusCode.OK, """{"status":1}""");
        await using var sp = Build("Production", TransactionalFallbackSettings(), handler: primary, fallbackHandler: fallback);

        await sp.GetRequiredService<ITransactionalSms>().SendAsync(
            "09121234567", "654321", ["test"], TestContext.Current.CancellationToken);

        fallback.Requests.ShouldHaveSingleItem();
    }

    private sealed class CallbackHandler(Func<CancellationToken, HttpResponseMessage> send) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => Task.FromResult(send(cancellationToken));
    }

    [Theory]
    [InlineData("Kavenegar")]
    [InlineData("Fake")]
    [InlineData("Unknown")]
    public void A_fallback_equal_to_the_primary_fake_or_unknown_fails_in_production(string fallback)
    {
        var settings = Kavenegar();
        settings["Identity:SmsFallbackProvider"] = fallback;
        using var sp = Build("Production", settings);

        Validate(sp).ShouldNotBeNull();
    }

    [Fact]
    public async Task Provider_key_never_reaches_a_log()
    {
        const string hash = "Abc123+/xyz";
        var settings = Kavenegar();
        settings["Identity:Sms:AndroidAppHash"] = hash;
        var logs = new CapturingLogs();
        var handler = new StubHandler(HttpStatusCode.OK, """{"return":{"status":200,"message":"ok"},"entries":[]}""");
        await using var sp = Build("Production", settings, logs, handler);

        await sp.GetRequiredService<ISmsSender>().SendOtpAsync(PhoneNumber.Create("09121234567").Value, "4821", TestContext.Current.CancellationToken);

        handler.Requests.ShouldHaveSingleItem();
        logs.Lines.ShouldNotContain(l => l.Contains(ProviderKey, StringComparison.Ordinal));
        logs.Lines.ShouldNotContain(l => l.Contains("09121234567", StringComparison.Ordinal));
        logs.Lines.ShouldNotContain(l => l.Contains("4821", StringComparison.Ordinal));
        logs.Lines.ShouldNotContain(l => l.Contains(hash, StringComparison.Ordinal) || l.Contains(Uri.EscapeDataString(hash), StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void The_outbox_consumer_dispatcher_and_cleanup_are_registered()
    {
        using var sp = Build("Development", new() { ["Identity:SmsProvider"] = "Fake" });
        using var scope = sp.CreateScope();

        scope.ServiceProvider.GetServices<IIntegrationEventConsumer<OtpSmsRequested>>().ShouldHaveSingleItem().ShouldBeOfType<OtpSmsJobEnqueuer>();
        var hosted = sp.GetServices<IHostedService>().ToList();
        hosted.OfType<OutboxDispatcher<IdentityDbContext>>().Count().ShouldBe(1);
        hosted.OfType<IdentityCleanup>().Count().ShouldBe(1);
        sp.GetRequiredService<IOtpCodeProtector>().ShouldBeOfType<DataProtectionOtpCodeProtector>();
    }
}
