using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Metadata.Conventions;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace Dokoon.BuildingBlocks.Infrastructure.Persistence.Conventions;

internal static class DokoonConventions
{
    public static void AddDokoonConventions(this ModelConfigurationBuilder builder)
    {
        builder.Properties<DateTimeOffset>().HaveConversion<UtcDateTimeOffsetConverter>();
        builder.Conventions.Add(_ => new ForbidDateTimeConvention());
    }
}

/// <summary>Npgsql only writes offset zero to timestamptz.</summary>
internal sealed class UtcDateTimeOffsetConverter()
    : ValueConverter<DateTimeOffset, DateTimeOffset>(v => v.ToUniversalTime(), v => v.ToUniversalTime());

/// <summary>DateTime carries no reliable zone, so models may not use it.</summary>
internal sealed class ForbidDateTimeConvention : IModelFinalizingConvention
{
    public void ProcessModelFinalizing(IConventionModelBuilder modelBuilder, IConventionContext<IConventionModelBuilder> context)
    {
        var offenders = modelBuilder.Metadata.GetEntityTypes()
            .SelectMany(e => e.GetProperties().Select(p => (Entity: e, Property: p)))
            .Where(x => (Nullable.GetUnderlyingType(x.Property.ClrType) ?? x.Property.ClrType) == typeof(DateTime))
            .Select(x => $"{x.Entity.ClrType.Name}.{x.Property.Name}")
            .ToArray();

        if (offenders.Length > 0)
        {
            throw new InvalidOperationException(
                $"DateTime is not allowed in the model, use DateTimeOffset: {string.Join(", ", offenders)}");
        }
    }
}
