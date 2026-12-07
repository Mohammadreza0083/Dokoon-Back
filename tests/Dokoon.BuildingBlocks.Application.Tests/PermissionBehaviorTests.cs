using Dokoon.BuildingBlocks.Application.Behaviors;
using Dokoon.BuildingBlocks.Application.Security;
using Mediator;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace Dokoon.BuildingBlocks.Application.Tests;

public sealed record BanCommand(Guid ActorUserId) : ICommand<Result<string>>, IAdminRequest
{
    public string? Permission => "users.ban";
}

/// <summary>E3 T4: admin commands are checked in the pipeline, deny by default.</summary>
public sealed class PermissionBehaviorTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private static ValueTask<Result<string>> Next<T>(T _, CancellationToken __) => ValueTask.FromResult(Result<string>.Success("ok"));

    private static IServiceProvider With(IPermissionChecker? checker)
    {
        var services = new ServiceCollection();
        if (checker is not null) services.AddSingleton(checker);
        return services.BuildServiceProvider();
    }

    [Fact]
    public async Task Ordinary_messages_pass_without_a_checker()
    {
        var behavior = new PermissionBehavior<PingCommand, Result<string>>(With(null));

        (await behavior.Handle(new PingCommand("ali"), Next, Ct)).Value.ShouldBe("ok");
    }

    [Fact]
    public async Task Admin_command_without_a_registered_checker_is_forbidden()
    {
        var behavior = new PermissionBehavior<BanCommand, Result<string>>(With(null));

        (await behavior.Handle(new BanCommand(Guid.NewGuid()), Next, Ct)).Error.ShouldBe(CommonErrors.Forbidden);
    }

    [Fact]
    public async Task Admin_command_without_the_permission_is_forbidden_and_never_runs()
    {
        var actor = Guid.NewGuid();
        var checker = Substitute.For<IPermissionChecker>();
        checker.HasAsync(actor, "users.ban", Arg.Any<CancellationToken>()).Returns(false);
        var behavior = new PermissionBehavior<BanCommand, Result<string>>(With(checker));
        var called = false;

        var result = await behavior.Handle(new BanCommand(actor), (m, ct) => { called = true; return Next(m, ct); }, Ct);

        result.Error.ShouldBe(CommonErrors.Forbidden);
        called.ShouldBeFalse();
    }

    [Fact]
    public async Task Admin_command_with_the_permission_runs()
    {
        var actor = Guid.NewGuid();
        var checker = Substitute.For<IPermissionChecker>();
        checker.HasAsync(actor, "users.ban", Arg.Any<CancellationToken>()).Returns(true);
        var behavior = new PermissionBehavior<BanCommand, Result<string>>(With(checker));

        (await behavior.Handle(new BanCommand(actor), Next, Ct)).Value.ShouldBe("ok");
    }

    [Fact]
    public async Task An_empty_actor_is_forbidden_without_asking_the_checker()
    {
        var checker = Substitute.For<IPermissionChecker>();
        var behavior = new PermissionBehavior<BanCommand, Result<string>>(With(checker));

        (await behavior.Handle(new BanCommand(Guid.Empty), Next, Ct)).Error.ShouldBe(CommonErrors.Forbidden);
        await checker.DidNotReceive().HasAsync(Arg.Any<Guid>(), Arg.Any<string?>(), Arg.Any<CancellationToken>());
    }
}
