using Dokoon.BuildingBlocks.Application.Paging;

namespace Dokoon.BuildingBlocks.Application.Tests;

public sealed class CursorTests
{
    [Fact]
    public void Round_trips()
    {
        var p = new CursorPosition(new DateTimeOffset(2026, 11, 28, 6, 30, 0, TimeSpan.Zero), Ids.New());
        var encoded = CursorCodec.Encode(p);

        encoded.Length.ShouldBeLessThanOrEqualTo(CursorCodec.MaxLength);
        encoded.ShouldMatch("^[A-Za-z0-9_-]+$");
        CursorCodec.TryDecode(encoded, out var back).ShouldBeTrue();
        back.ShouldBe(p);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("!!!")]
    [InlineData("AAAA")]
    public void Malformed_cursor_is_rejected(string? cursor)
        => CursorCodec.TryDecode(cursor, out _).ShouldBeFalse();

    [Fact]
    public void Oversized_cursor_is_rejected_before_decoding()
        => CursorCodec.TryDecode(new string('A', CursorCodec.MaxLength + 1), out _).ShouldBeFalse();

    [Theory]
    [InlineData(0, false)]
    [InlineData(1, true)]
    [InlineData(50, true)]
    [InlineData(51, false)]
    public void Page_limit_is_bounded(int limit, bool valid)
        => new PageRequestValidator().Validate(new PageRequest(null, limit)).IsValid.ShouldBe(valid);

    [Fact]
    public void Undecodable_cursor_fails_validation()
        => new PageRequestValidator().Validate(new PageRequest("!!!", 20)).IsValid.ShouldBeFalse();
}
