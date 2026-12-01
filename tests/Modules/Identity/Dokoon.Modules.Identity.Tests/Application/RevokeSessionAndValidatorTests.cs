using Dokoon.Modules.Identity.Application.Abstractions;
using Dokoon.Modules.Identity.Application.RefreshSession;
using Dokoon.Modules.Identity.Application.RevokeSession;
using Microsoft.Extensions.Time.Testing;

namespace Dokoon.Modules.Identity.Tests.Application;

public sealed class RevokeSessionAndValidatorTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 2, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task Logout_revokes_the_callers_session_with_the_logout_reason()
    {
        var revoker = Substitute.For<ISessionRevoker>();
        var id = Guid.CreateVersion7();

        var result = await new RevokeSessionCommandHandler(revoker, new FakeTimeProvider(Now))
            .Handle(new RevokeSessionCommand(id), CancellationToken.None);

        result.IsSuccess.ShouldBeTrue();
        await revoker.Received(1).RevokeSessionAsync(id, "logout", Now, Arg.Any<CancellationToken>());
    }

    [Theory]
    [InlineData("x", true)]
    [InlineData("", false)]
    [InlineData("   ", false)]
    public void The_refresh_token_is_required(string token, bool valid)
        => new RefreshSessionCommandValidator().Validate(new RefreshSessionCommand(token)).IsValid.ShouldBe(valid);

    [Fact]
    public void The_refresh_token_length_is_bounded()
    {
        var validator = new RefreshSessionCommandValidator();
        validator.Validate(new RefreshSessionCommand(new string('t', 128))).IsValid.ShouldBeTrue();
        validator.Validate(new RefreshSessionCommand(new string('t', 129))).IsValid.ShouldBeFalse();
    }

    [Fact]
    public void The_session_id_is_required()
    {
        var validator = new RevokeSessionCommandValidator();
        validator.Validate(new RevokeSessionCommand(Guid.Empty)).IsValid.ShouldBeFalse();
        validator.Validate(new RevokeSessionCommand(Guid.CreateVersion7())).IsValid.ShouldBeTrue();
    }
}
