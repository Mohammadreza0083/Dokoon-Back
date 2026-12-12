using System.Text.Json;
using Dokoon.Modules.Content.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Dokoon.Modules.Content.Infrastructure.Persistence;

/// <summary>Small lists and maps stored as jsonb, compared by value so changes are detected.</summary>
internal static class JsonColumns
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web);

    public static PropertyBuilder<IReadOnlyList<string>> AsJsonList(this PropertyBuilder<IReadOnlyList<string>> property)
        => property
            .HasColumnType("jsonb")
            .HasConversion(
                v => JsonSerializer.Serialize(v, Options),
                v => JsonSerializer.Deserialize<List<string>>(v, Options) ?? new List<string>(),
                new ValueComparer<IReadOnlyList<string>>(
                    (a, b) => a!.SequenceEqual(b!),
                    v => v.Aggregate(0, (h, s) => HashCode.Combine(h, s.GetHashCode(StringComparison.Ordinal))),
                    v => v.ToList()));

    public static PropertyBuilder<IReadOnlyDictionary<string, bool>> AsJsonMap(this PropertyBuilder<IReadOnlyDictionary<string, bool>> property)
        => property
            .HasColumnType("jsonb")
            .HasConversion(
                v => JsonSerializer.Serialize(v, Options),
                v => JsonSerializer.Deserialize<Dictionary<string, bool>>(v, Options) ?? new Dictionary<string, bool>(),
                new ValueComparer<IReadOnlyDictionary<string, bool>>(
                    (a, b) => SameMap(a!, b!),
                    v => v.Count,
                    v => new Dictionary<string, bool>(v, StringComparer.Ordinal)));

    private static bool SameMap(IReadOnlyDictionary<string, bool> a, IReadOnlyDictionary<string, bool> b)
        => a.Count == b.Count && a.All(kv => b.TryGetValue(kv.Key, out var value) && value == kv.Value);
}

internal sealed class AppConfigConfiguration : IEntityTypeConfiguration<AppConfig>
{
    public void Configure(EntityTypeBuilder<AppConfig> builder)
    {
        builder.ToTable("app_config");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.MinVersion).HasMaxLength(20).IsRequired();
        builder.Property(x => x.DefaultMap).HasMaxLength(16).IsRequired();
        builder.Property(x => x.Maps).AsJsonList().IsRequired();
        builder.Property(x => x.Features).AsJsonMap().IsRequired();
    }
}

internal sealed class ContentPageConfiguration : IEntityTypeConfiguration<ContentPage>
{
    public void Configure(EntityTypeBuilder<ContentPage> builder)
    {
        builder.ToTable("content_pages");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.Key).HasConversion<string>().HasMaxLength(16);
        builder.Property(x => x.Title).HasMaxLength(ContentPage.MaxTitleLength).IsRequired();
        builder.Property(x => x.Body).HasMaxLength(ContentPage.MaxBodyLength).IsRequired();
        builder.Property(x => x.Version).HasMaxLength(ContentPage.MaxVersionLength).IsRequired();
        builder.Ignore(x => x.IsPublished);
        builder.HasIndex(x => new { x.Key, x.PublishedAt });
    }
}

internal sealed class DocTypeConfiguration : IEntityTypeConfiguration<DocType>
{
    public void Configure(EntityTypeBuilder<DocType> builder)
    {
        builder.ToTable("doc_types");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.Audience).HasConversion<string>().HasMaxLength(16);
        builder.Property(x => x.Label).HasMaxLength(DocType.MaxLabelLength).IsRequired();
        builder.Property(x => x.Hint).HasMaxLength(DocType.MaxHintLength);
        builder.Property(x => x.Accept).AsJsonList().IsRequired();
        builder.Property(x => x.Key).HasMaxLength(DocType.MaxKeyLength).IsRequired();
        builder.Property(x => x.Stage).HasConversion<string>().HasMaxLength(16);
        builder.HasIndex(x => new { x.Audience, x.Key }).IsUnique().HasFilter("key <> ''");
        builder.HasIndex(x => new { x.Audience, x.IsActive, x.SortOrder });
    }
}

internal sealed class RejectReasonConfiguration : IEntityTypeConfiguration<RejectReason>
{
    public void Configure(EntityTypeBuilder<RejectReason> builder)
    {
        builder.ToTable("reject_reasons");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.Label).HasMaxLength(RejectReason.MaxLabelLength).IsRequired();
    }
}

internal sealed class FaqConfiguration : IEntityTypeConfiguration<Faq>
{
    public void Configure(EntityTypeBuilder<Faq> builder)
    {
        builder.ToTable("faqs");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.Question).HasMaxLength(Faq.MaxQuestionLength).IsRequired();
        builder.Property(x => x.Answer).HasMaxLength(Faq.MaxAnswerLength).IsRequired();
    }
}

internal sealed class SupportContactConfiguration : IEntityTypeConfiguration<SupportContact>
{
    public void Configure(EntityTypeBuilder<SupportContact> builder)
    {
        builder.ToTable("support_contacts");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.Kind).HasMaxLength(16).IsRequired();
        builder.Property(x => x.Title).HasMaxLength(SupportContact.MaxTextLength).IsRequired();
        builder.Property(x => x.Value).HasMaxLength(SupportContact.MaxTextLength).IsRequired();
    }
}

internal sealed class SocialLinkConfiguration : IEntityTypeConfiguration<SocialLink>
{
    public void Configure(EntityTypeBuilder<SocialLink> builder)
    {
        builder.ToTable("social_links");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).ValueGeneratedNever();
        builder.Property(x => x.Title).HasMaxLength(SocialLink.MaxTextLength).IsRequired();
        builder.Property(x => x.Handle).HasMaxLength(SocialLink.MaxTextLength).IsRequired();
        builder.Property(x => x.Url).HasMaxLength(SocialLink.MaxTextLength).IsRequired();
    }
}
