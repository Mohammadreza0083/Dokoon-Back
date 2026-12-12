using System.Diagnostics.Metrics;
using Dokoon.Modules.Payments.Application.Abstractions;
using Microsoft.Extensions.Logging;

namespace Dokoon.Modules.Payments.Infrastructure;

/// <summary>One structured warning per payment incident, plus the counter the Grafana alert reads.</summary>
public sealed partial class PaymentAlerts(ILogger<PaymentAlerts> logger) : IPaymentAlerts
{
    public const int AlertEventId = 9100;

    private static readonly Meter Meter = new("Dokoon.Payments");
    private static readonly Counter<long> Alerts = Meter.CreateCounter<long>("dokoon.payments.alerts");

    public void Raise(string code, Guid subjectId)
    {
        Alerts.Add(1, new KeyValuePair<string, object?>("code", code));
        LogAlert(logger, code, subjectId);
    }

    [LoggerMessage(EventId = AlertEventId, EventName = "PaymentAlert", Level = LogLevel.Warning, Message = "PaymentAlert {AlertCode} for {SubjectId}")]
    private static partial void LogAlert(ILogger logger, string alertCode, Guid subjectId);
}
