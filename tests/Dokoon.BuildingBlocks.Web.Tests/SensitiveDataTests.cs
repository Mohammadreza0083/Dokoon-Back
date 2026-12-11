using Dokoon.BuildingBlocks.Web.Observability;
using Serilog.Events;
using Serilog.Parsing;

namespace Dokoon.BuildingBlocks.Web.Tests;

public sealed class SensitiveDataTests
{
    [Theory]
    [InlineData("09123456789", "0912***6789")]
    [InlineData("\u06F0\u06F9\u06F1\u06F2\u06F3\u06F4\u06F5\u06F6\u06F7\u06F8\u06F9", "0912***6789")]
    [InlineData("123", "***")]
    [InlineData(null, "***")]
    public void Masks_phone(string? input, string expected) => SensitiveData.MaskPhone(input).ShouldBe(expected);

    [Theory]
    [InlineData("Phone", "09123456789", "0912***6789")]
    [InlineData("phoneNumber", "09123456789", "0912***6789")]
    [InlineData("Token", "abc.def", "***")]
    [InlineData("RefreshToken", "r-1", "***")]
    [InlineData("OtpCode", "1234", "***")]
    [InlineData("Address", "Tehran, Valiasr 12", "***")]
    [InlineData("Sheba", "IR890000000000000012344567", "***")]
    [InlineData("NationalId", "1234567891", "***")]
    [InlineData("Plate", "TEST-1234", "***")]
    [InlineData("OrderId", "o-1", "o-1")]
    public void Enricher_masks_sensitive_properties(string name, string value, string expected)
    {
        var evt = new LogEvent(DateTimeOffset.UtcNow, LogEventLevel.Information, null,
            new MessageTemplateParser().Parse($"x {{{name}}}"), [new LogEventProperty(name, new ScalarValue(value))]);

        new SensitivePropertyMasker().Enrich(evt, new NullPropertyFactory());

        ((ScalarValue)evt.Properties[name]).Value.ShouldBe(expected);
    }

    [Fact]
    public void Enricher_masks_sensitive_values_nested_inside_destructured_objects()
    {
        var request = new StructureValue([new LogEventProperty("Phone", new ScalarValue("09123456789")),
            new LogEventProperty("Items", new SequenceValue([new StructureValue([new LogEventProperty("Token", new ScalarValue("tok-1"))])])),
            new LogEventProperty("Extra", new DictionaryValue([new(new ScalarValue("Password"), new ScalarValue("pw-1"))]))]);
        var evt = new LogEvent(DateTimeOffset.UtcNow, LogEventLevel.Information, null,
            new MessageTemplateParser().Parse("x {@Request}"), [new LogEventProperty("Request", request)]);

        new SensitivePropertyMasker().Enrich(evt, new NullPropertyFactory());

        var rendered = evt.RenderMessage();
        rendered.ShouldContain("0912***6789");
        rendered.ShouldNotContain("09123456789");
        rendered.ShouldNotContain("tok-1");
        rendered.ShouldNotContain("pw-1");
    }

    private sealed class NullPropertyFactory : Serilog.Core.ILogEventPropertyFactory
    {
        public LogEventProperty CreateProperty(string name, object? value, bool destructureObjects = false) => new(name, new ScalarValue(value));
    }
}
