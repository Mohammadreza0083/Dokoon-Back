using Dokoon.Modules.Identity.Application.Abstractions;
using Dokoon.Modules.Identity.Application.Suspension;
using Dokoon.Modules.Identity.Contracts;
using Dokoon.Modules.Identity.Domain.Users;
using Microsoft.Extensions.Time.Testing;

namespace Dokoon.Modules.Identity.Tests.Application;

/// <summary>E3 T1 (B-15): suspension and reinstatement, with instant revocation and an inbox.</summary>
public sealed class SuspendUserCommandHandlerTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 4, 10, 0, 0, TimeSpan.Zero);
    private readonly IUserRepository _users = Substitute.For<IUserRepository>();
    private readonly ISessionRevoker _revoker = Substitute.For<ISessionRevoker>();
    private readonly IMessageInbox _inbox = Substitute.For<IMessageInbox>();
    private readonly FakeTimeProvider _clock = new(Now);
    private readonly User _user = User.Register(PhoneNumber.Create("09121234567").Value, Now.AddDays(-30));

    public SuspendUserCommandHandlerTests()
    {
        _users.GetByIdAsync(_user.Id, Arg.Any<CancellationToken>()).Returns(_user);
        _inbox.TryMarkProcessedAsync(Arg.Any<Guid>(), Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(true);
    }

    private SuspendUserCommandHandler Suspender() => new(_users, _revoker, _inbox, _clock);

    private ReinstateUserCommandHandler Reinstater() => new(_users, _inbox);

    [Fact]
    public async Task A_ban_suspends_the_user_and_revokes_every_session()
    {
        var result = await Suspender().Handle(new SuspendUserCommand(_user.Id, SuspensionReasons.Banned), CancellationToken.None);

        result.IsSuccess.ShouldBeTrue();
        _user.Status.ShouldBe(UserStatus.Suspended);
        await _revoker.Received(1).RevokeAllForUserAsync(_user.Id, SuspensionReasons.Banned, Now, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Account_deletion_deletes_the_user_and_revokes_every_session()
    {
        var result = await Suspender().Handle(new SuspendUserCommand(_user.Id, SuspensionReasons.AccountDeleted), CancellationToken.None);

        result.IsSuccess.ShouldBeTrue();
        _user.Status.ShouldBe(UserStatus.Deleted);
        _user.DeletedAt.ShouldBe(Now);
        await _revoker.Received(1).RevokeAllForUserAsync(_user.Id, SuspensionReasons.AccountDeleted, Now, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Duplicate_event_is_processed_once()
    {
        var messageId = Guid.NewGuid();
        _inbox.TryMarkProcessedAsync(messageId, SuspensionConsumers.Suspend, Arg.Any<CancellationToken>()).Returns(true, false);

        await Suspender().Handle(new SuspendUserCommand(_user.Id, SuspensionReasons.Banned, messageId), CancellationToken.None);
        var second = await Suspender().Handle(new SuspendUserCommand(_user.Id, SuspensionReasons.Banned, messageId), CancellationToken.None);

        second.IsSuccess.ShouldBeTrue();
        await _revoker.Received(1).RevokeAllForUserAsync(Arg.Any<Guid>(), Arg.Any<string>(), Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task An_admin_command_without_a_message_id_skips_the_inbox()
    {
        await Suspender().Handle(new SuspendUserCommand(_user.Id, SuspensionReasons.Banned), CancellationToken.None);

        await _inbox.DidNotReceiveWithAnyArgs().TryMarkProcessedAsync(default, default!, default);
    }

    [Fact]
    public async Task An_unknown_user_succeeds_with_nothing_to_do()
    {
        var result = await Suspender().Handle(new SuspendUserCommand(Guid.NewGuid(), SuspensionReasons.Banned), CancellationToken.None);

        result.IsSuccess.ShouldBeTrue();
        await _revoker.DidNotReceiveWithAnyArgs().RevokeAllForUserAsync(default, default!, default, default);
    }

    [Fact]
    public async Task Reinstated_user_is_active_again()
    {
        _user.Suspend();

        var result = await Reinstater().Handle(new ReinstateUserCommand(_user.Id, Guid.NewGuid()), CancellationToken.None);

        result.IsSuccess.ShouldBeTrue();
        _user.IsActive.ShouldBeTrue();
    }

    [Fact]
    public async Task Reinstating_a_deleted_user_keeps_them_deleted()
    {
        _user.Delete(Now);

        var result = await Reinstater().Handle(new ReinstateUserCommand(_user.Id), CancellationToken.None);

        result.IsSuccess.ShouldBeTrue();
        _user.Status.ShouldBe(UserStatus.Deleted);
    }

    [Theory]
    [InlineData("banned", true)]
    [InlineData("account-deleted", true)]
    [InlineData("", false)]
    [InlineData("deleted", false)]
    public void The_reason_must_be_a_known_one(string reason, bool valid)
        => new SuspendUserCommandValidator().Validate(new SuspendUserCommand(Guid.NewGuid(), reason)).IsValid.ShouldBe(valid);

    [Fact]
    public void An_empty_user_id_is_rejected()
    {
        new SuspendUserCommandValidator().Validate(new SuspendUserCommand(Guid.Empty, SuspensionReasons.Banned)).IsValid.ShouldBeFalse();
        new ReinstateUserCommandValidator().Validate(new ReinstateUserCommand(Guid.Empty)).IsValid.ShouldBeFalse();
    }
}
