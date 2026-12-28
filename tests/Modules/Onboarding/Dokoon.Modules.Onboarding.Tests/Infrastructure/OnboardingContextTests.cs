using Dokoon.Modules.Onboarding.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Dokoon.Modules.Onboarding.Tests.Infrastructure;

public sealed class OnboardingContextTests
{
    [Theory]
    [InlineData(typeof(Dokoon.Modules.Onboarding.Domain.Courier), "NationalId")]
    [InlineData(typeof(Dokoon.Modules.Onboarding.Domain.Courier), "Sheba")]
    [InlineData(typeof(Dokoon.Modules.Onboarding.Domain.Fleet), "Sheba")]
    [InlineData(typeof(Dokoon.Modules.Onboarding.Domain.RestaurantApplication), "Sheba")]
    [InlineData(typeof(Dokoon.Modules.Onboarding.Domain.ShebaChangeRequest), "NewSheba")]
    [InlineData(typeof(Dokoon.Modules.Onboarding.Domain.ShebaChangeRequest), "PreviousSheba")]
    public void Sensitive_fields_use_encryption_converters(Type entity, string property)
    {
        using var context = OnboardingDbContext.Create("Host=localhost;Database=dokoon_model_only");
        var mapping = context.Model.FindEntityType(entity)!.FindProperty(property)!;
        mapping.GetValueConverter().ShouldNotBeNull();
        mapping.GetMaxLength().GetValueOrDefault().ShouldBeGreaterThan(34);
    }

    [Fact]
    public void Reversing_the_encryption_migration_guards_against_ciphertext_before_shrinking()
    {
        using var context = OnboardingDbContext.Create("Host=localhost;Database=dokoon_model_only");
        var script = context.GetService<IMigrator>().GenerateScript(
            "20261229010000_Onboarding_FieldEncryption", "20261228162815_Onboarding_ShebaDecisions");
        var guard = script.IndexOf("Cannot reverse field encryption migration while ciphertext exists.", StringComparison.Ordinal);
        var alter = script.IndexOf("ALTER TABLE", StringComparison.Ordinal);
        (guard >= 0 && alter > guard).ShouldBeTrue();
    }

    [Fact]
    public void The_onboarding_module_owns_an_independent_outbox_and_inbox()
    {
        using var context = OnboardingDbContext.Create("Host=localhost;Database=dokoon_model_only");

        context.Model.GetDefaultSchema().ShouldBe("onboarding");
        context.Model.GetEntityTypes().Select(entity => entity.GetTableName()).ShouldContain("outbox_messages");
        context.Model.GetEntityTypes().Select(entity => entity.GetTableName()).ShouldContain("inbox_messages");
        context.Database.HasPendingModelChanges().ShouldBeFalse();
        context.Database.GetMigrations().ShouldContain(migration => migration.EndsWith("_Onboarding_Initial", StringComparison.Ordinal));
    }
}
