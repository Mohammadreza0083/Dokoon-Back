using Serilog.Core;
using Serilog.Events;

namespace Dokoon.BuildingBlocks.Web.Observability;

/// <summary>
/// Last line of defence: masks log properties by name, including those nested in destructured objects.
/// Code must still not log secrets: text interpolated into a message cannot be recognised here.
/// </summary>
public sealed class SensitivePropertyMasker : ILogEventEnricher
{
    private static readonly HashSet<string> Phones = new(StringComparer.OrdinalIgnoreCase)
    {
        "Phone", "PhoneNumber", "Mobile",
    };

    private static readonly HashSet<string> Secrets = new(StringComparer.OrdinalIgnoreCase)
    {
        "Address", "Token", "AccessToken", "RefreshToken", "Code", "Otp", "OtpCode", "Password", "Secret",
        "Authorization", "Sheba", "NationalId", "Plate",
    };

    public void Enrich(LogEvent logEvent, ILogEventPropertyFactory propertyFactory)
    {
        ArgumentNullException.ThrowIfNull(logEvent);
        foreach (var (name, value) in logEvent.Properties.ToArray())
        {
            var masked = Mask(name, value);
            if (!ReferenceEquals(masked, value))
            {
                logEvent.AddOrUpdateProperty(new LogEventProperty(name, masked));
            }
        }
    }

    private static LogEventPropertyValue Mask(string name, LogEventPropertyValue value)
    {
        if (Secrets.Contains(name))
        {
            return new ScalarValue(SensitiveData.Redacted);
        }

        if (Phones.Contains(name))
        {
            return new ScalarValue(SensitiveData.MaskPhone((value as ScalarValue)?.Value?.ToString()));
        }

        return value switch
        {
            StructureValue s => new StructureValue(s.Properties.Select(p => new LogEventProperty(p.Name, Mask(p.Name, p.Value))), s.TypeTag),
            SequenceValue q => new SequenceValue(q.Elements.Select(e => Mask(string.Empty, e))),
            DictionaryValue d => new DictionaryValue(d.Elements.Select(e => new KeyValuePair<ScalarValue, LogEventPropertyValue>(
                e.Key, Mask(e.Key.Value?.ToString() ?? string.Empty, e.Value)))),
            _ => value,
        };
    }
}
