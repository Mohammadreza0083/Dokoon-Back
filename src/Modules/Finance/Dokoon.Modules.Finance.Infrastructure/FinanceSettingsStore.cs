using System.Text.Json;
using Dokoon.Modules.Finance.Application;
using Dokoon.Modules.Finance.Contracts;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.Extensions.Options;

namespace Dokoon.Modules.Finance.Infrastructure;

/// <summary>Initial server values, used only until an administrator saves the first settings revision.</summary>
public sealed class FinanceDefaults
{
    public decimal? DefaultCommissionRate { get; set; }
    public CashDebtDefaults Debt { get; set; } = new();
    public long PayoutApprovalThreshold { get; set; } = Dokoon.SharedKernel.PayoutApproval.DefaultThreshold;
}

public sealed class CashDebtDefaults
{
    public long? DefaultCap { get; set; }
    public int WarnPercent { get; set; }
}

/// <summary>One saved change. The newest row of a section is its current value; older rows are its audit history.</summary>
public sealed record FinanceSettingsRevision(string Section, Guid ActorUserId, DateTimeOffset At, string BeforeJson,
    string AfterJson, string Reason, string? IpAddress)
{
    public long Id { get; private set; }
}

public sealed class FinanceSettingsStore(FinanceDbContext db, IOptions<FinanceDefaults> defaults)
    : IFinanceSettingsStore, IGlobalFinancePolicy, IFaultCostPolicy
{
    private const string FinanceSection = "finance";
    private const string FaultCostSection = "fault-costs";
    private static readonly JsonSerializerOptions Wire = new(JsonSerializerDefaults.Web);

    public async Task<GlobalFinancePolicy> ReadAsync(CancellationToken ct)
        => await CurrentAsync<GlobalFinancePolicy>(FinanceSection, ct)
            ?? new GlobalFinancePolicy(defaults.Value.DefaultCommissionRate!.Value, defaults.Value.Debt.DefaultCap,
                defaults.Value.Debt.WarnPercent, null, []);

    async Task<FaultCostPolicy> IFaultCostPolicy.ReadAsync(CancellationToken ct)
        => await CurrentAsync<FaultCostPolicy>(FaultCostSection, ct) ?? new FaultCostPolicy(null);

    public Task LockAsync(CancellationToken ct)
        => db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock({8233}, {0})", ct);

    public void Append(GlobalFinancePolicy before, GlobalFinancePolicy after, SettingsChange change)
        => Append(FinanceSection, before, after, change);

    public void Append(FaultCostPolicy before, FaultCostPolicy after, SettingsChange change)
        => Append(FaultCostSection, before, after, change);

    private async Task<T?> CurrentAsync<T>(string section, CancellationToken ct) where T : class
    {
        var json = await db.Set<FinanceSettingsRevision>().AsNoTracking().Where(row => row.Section == section)
            .OrderByDescending(row => row.Id).Select(row => row.AfterJson).FirstOrDefaultAsync(ct);
        return json is null ? null : JsonSerializer.Deserialize<T>(json, Wire)
            ?? throw new InvalidOperationException("The current finance settings revision is invalid.");
    }

    private void Append<T>(string section, T before, T after, SettingsChange change)
        => db.Set<FinanceSettingsRevision>().Add(new FinanceSettingsRevision(section, change.ActorUserId, change.At,
            JsonSerializer.Serialize(before, Wire), JsonSerializer.Serialize(after, Wire), change.Reason, change.IpAddress));

    internal static void Configure(EntityTypeBuilder<FinanceSettingsRevision> builder)
    {
        builder.ToTable("settings_revisions");
        builder.HasKey(row => row.Id);
        builder.Property(row => row.Id).UseIdentityAlwaysColumn();
        builder.Property(row => row.Section).HasMaxLength(32);
        builder.Property(row => row.BeforeJson).HasColumnType("jsonb");
        builder.Property(row => row.AfterJson).HasColumnType("jsonb");
        builder.Property(row => row.Reason).HasMaxLength(500);
        builder.Property(row => row.IpAddress).HasMaxLength(64);
        builder.HasIndex(row => new { row.Section, row.Id });
    }
}
