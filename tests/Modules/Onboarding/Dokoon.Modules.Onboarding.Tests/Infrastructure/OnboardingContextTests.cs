using Dokoon.Modules.Onboarding.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Dokoon.Modules.Onboarding.Tests.Infrastructure;

public sealed class OnboardingContextTests
{
    [Fact]
    public void The_onboarding_module_owns_an_independent_outbox_and_inbox()
    {
        using var context = OnboardingDbContext.Create("Host=localhost;Database=dokoon_model_only");

        context.Model.GetDefaultSchema().ShouldBe("onboarding");
        context.Model.GetEntityTypes().Select(entity => entity.GetTableName()).ShouldContain("outbox_messages");
        context.Model.GetEntityTypes().Select(entity => entity.GetTableName()).ShouldContain("inbox_messages");
        context.Database.GetMigrations().ShouldContain(migration => migration.EndsWith("_Onboarding_Initial", StringComparison.Ordinal));
    }
}
