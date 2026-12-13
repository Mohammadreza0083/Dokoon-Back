using Dokoon.Modules.Payments.Application.Refunds;
using Dokoon.Modules.Payments.Infrastructure;
using Dokoon.SharedKernel;
using Mediator;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using NSubstitute;

namespace Dokoon.Modules.Payments.Tests;

public sealed class ReconcileScheduleTests
{
    [Fact]
    public async Task Reconciliation_runs_at_0330_in_tehran_once_per_day()
    {
        var ct = TestContext.Current.CancellationToken;
        // In December, local 03:29 in Tehran is 23:59 UTC on the preceding day.
        var clock = new ObservedClock(new DateTimeOffset(2026, 12, 11, 23, 59, 0, TimeSpan.Zero));
        var firstRun = new TaskCompletionSource<DateOnly>(TaskCreationOptions.RunContinuationsAsynchronously);
        var secondRun = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var sender = Substitute.For<ISender>();
#pragma warning disable CA2012 // NSubstitute records the call to configure its ValueTask response.
        sender.Send(Arg.Any<ReconcileCommand>(), Arg.Any<CancellationToken>()).Returns(call =>
        {
            var day = call.Arg<ReconcileCommand>().Day;
            if (!firstRun.TrySetResult(day))
                secondRun.TrySetResult();

            return new ValueTask<Result<ReconciliationReport>>(new ReconciliationReport(day, 0, 0, 0, 0));
        });
#pragma warning restore CA2012
        await using var services = new ServiceCollection()
            .AddLogging()
            .AddSingleton<TimeProvider>(clock)
            .AddSingleton(sender)
            .AddSingleton(Options.Create(new PaymentsOptions()))
            .BuildServiceProvider();
        using var worker = ActivatorUtilities.CreateInstance<PaymentReconciler>(services);
        await worker.StartAsync(ct);
        try
        {
            await clock.TimerStarted.Task.WaitAsync(TimeSpan.FromSeconds(5), ct);
            firstRun.Task.IsCompleted.ShouldBeFalse();

            clock.Fake.Advance(TimeSpan.FromMinutes(1));
            (await firstRun.Task.WaitAsync(TimeSpan.FromSeconds(5), ct)).ShouldBe(new DateOnly(2026, 12, 11));

            clock.Fake.Advance(TimeSpan.FromHours(1));
            var completed = await Task.WhenAny(secondRun.Task, Task.Delay(TimeSpan.FromMilliseconds(250), ct));
            ct.ThrowIfCancellationRequested();
            completed.ShouldNotBeSameAs(secondRun.Task);
        }
        finally
        {
            await worker.StopAsync(ct);
        }
    }

    private sealed class ObservedClock(DateTimeOffset utcNow) : TimeProvider
    {
        public FakeTimeProvider Fake { get; } = new(utcNow);
        public TaskCompletionSource TimerStarted { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public override DateTimeOffset GetUtcNow() => Fake.GetUtcNow();
        public override TimeZoneInfo LocalTimeZone => Fake.LocalTimeZone;

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            var timer = Fake.CreateTimer(callback, state, dueTime, period);
            TimerStarted.TrySetResult();
            return timer;
        }
    }
}
