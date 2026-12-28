using Dokoon.BuildingBlocks.Infrastructure.IntegrationTests;
using Dokoon.BuildingBlocks.Infrastructure.Persistence;
using Dokoon.Modules.Identity.Application.Admins;
using Dokoon.Modules.Identity.Domain.Admins;
using Dokoon.Modules.Identity.Domain.Sessions;
using Dokoon.Modules.Identity.Domain.Users;
using Dokoon.Modules.Identity.Infrastructure;
using Dokoon.Modules.Identity.Infrastructure.Admins;
using Dokoon.Modules.Identity.Infrastructure.Persistence;
using Dokoon.Modules.Identity.Infrastructure.Sessions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Npgsql;

namespace Dokoon.Modules.Identity.IntegrationTests;

/// <summary>E3 T4 (B-14): admin lockout, audit, setup tokens and bootstrap on real Postgres (app role).</summary>
[Collection(nameof(PostgresCollection))]
public sealed class AdminPersistenceTests(PostgresFixture db) : IAsyncLifetime
{
    private static readonly string Key = Convert.ToBase64String(Enumerable.Range(1, 32).Select(i => (byte)(i + 3)).ToArray()); // synthetic, built at run time
    private static readonly string BootstrapPassword = "boot-" + Guid.NewGuid().ToString("N"); // built at run time
    private static CancellationToken Ct => TestContext.Current.CancellationToken;
    private static readonly DateTimeOffset Now = new(2026, 12, 4, 9, 0, 0, TimeSpan.Zero);

    public async ValueTask InitializeAsync()
    {
        await using var owner = IdentityDbContext.Create(db.Owner);
        await owner.Database.MigrateAsync(Ct);
        await owner.Database.ExecuteSqlRawAsync(
            "DELETE FROM identity.admin_setup_tokens; DELETE FROM identity.admin_lockouts; DELETE FROM identity.audit_entries; DELETE FROM identity.admin_users;", Ct);
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private sealed class Factory(string connection) : IDbContextFactory<IdentityDbContext>
    {
        public IdentityDbContext CreateDbContext() => IdentityDbContext.Create(connection);
    }

    private static PhoneNumber NewPhone()
        => PhoneNumber.Create("0914" + Random.Shared.Next(0, 9_999_999).ToString("D7", System.Globalization.CultureInfo.InvariantCulture)).Value;

    private async Task<AdminUser> SeedAdminAsync(params string[] permissions)
    {
        await using var ctx = IdentityDbContext.Create(db.App);
        var admin = AdminUser.Create(NewPhone(), permissions, null, Now).Value;
        new AdminUserRepository(ctx).Add(admin);
        await ctx.SaveChangesAsync(Ct);
        return admin;
    }

    [Fact]
    public async Task An_admin_round_trips_with_its_permissions()
    {
        var admin = await SeedAdminAsync(AdminPermissions.UsersView, AdminPermissions.UsersBan);

        await using var read = IdentityDbContext.Create(db.App);
        var loaded = await new AdminUserRepository(read).GetByPhoneAsync(PhoneNumber.Create(admin.Phone).Value, Ct);
        loaded.ShouldNotBeNull();
        loaded.Permissions.ShouldBe([AdminPermissions.UsersView, AdminPermissions.UsersBan], ignoreOrder: true);
        loaded.NeedsPassword.ShouldBeTrue();
        (await new AdminUserRepository(read).AnyAsync(Ct)).ShouldBeTrue();
    }

    [Fact]
    public async Task Five_wrong_passwords_lock_for_15_minutes_even_after_rollback()
    {
        var admin = await SeedAdminAsync();
        var lockout = new AdminLockout(new Factory(db.App));

        await using (var ctx = IdentityDbContext.Create(db.App))
        {
            var unitOfWork = new EfUnitOfWork<IdentityDbContext>(ctx);
            await unitOfWork.BeginAsync(Ct);
            for (var i = 0; i < AdminPasswordPolicy.MaxFailures; i++) await lockout.RecordFailureAsync(admin.Id, Now, Ct);
            await unitOfWork.RollbackAsync(Ct);
        }

        (await lockout.IsLockedAsync(admin.Id, Now.AddMinutes(14), Ct)).ShouldBeTrue();
        (await lockout.IsLockedAsync(admin.Id, Now.AddMinutes(15).AddSeconds(1), Ct)).ShouldBeFalse();
    }

    [Fact]
    public async Task Four_failures_do_not_lock_and_a_reset_clears_them()
    {
        var admin = await SeedAdminAsync();
        var lockout = new AdminLockout(new Factory(db.App));

        for (var i = 0; i < AdminPasswordPolicy.MaxFailures - 1; i++) await lockout.RecordFailureAsync(admin.Id, Now, Ct);
        (await lockout.IsLockedAsync(admin.Id, Now, Ct)).ShouldBeFalse();

        await lockout.ResetAsync(admin.Id, Ct);
        await lockout.RecordFailureAsync(admin.Id, Now, Ct);
        (await lockout.IsLockedAsync(admin.Id, Now, Ct)).ShouldBeFalse();
    }

    [Fact]
    public async Task Audit_entry_is_written_in_the_same_transaction()
    {
        var committed = AuditEntry.Record(null, AuditActions.AdminCreated, "admin", "committed", null, Now);
        var rolledBack = AuditEntry.Record(null, AuditActions.AdminCreated, "admin", "rolled-back", null, Now);

        foreach (var (entry, commit) in new[] { (committed, true), (rolledBack, false) })
        {
            await using var ctx = IdentityDbContext.Create(db.App);
            var unitOfWork = new EfUnitOfWork<IdentityDbContext>(ctx);
            await unitOfWork.BeginAsync(Ct);
            new AuditLog(ctx).Record(entry);
            if (commit) { await unitOfWork.CommitAsync(Ct); } else { await unitOfWork.RollbackAsync(Ct); }
        }

        await using var read = IdentityDbContext.Create(db.App);
        (await read.AuditEntries.AnyAsync(e => e.Id == committed.Id, Ct)).ShouldBeTrue();
        (await read.AuditEntries.AnyAsync(e => e.Id == rolledBack.Id, Ct)).ShouldBeFalse();
    }

    [Fact]
    public async Task Audit_rows_cannot_be_updated_by_the_app_role()
    {
        var entry = AuditEntry.Record(null, AuditActions.AdminCreated, "admin", "immutable", null, Now);
        await using (var ctx = IdentityDbContext.Create(db.App))
        {
            ctx.AuditEntries.Add(entry);
            await ctx.SaveChangesAsync(Ct);
        }

        await using var app = IdentityDbContext.Create(db.App);
        var update = await Should.ThrowAsync<PostgresException>(() =>
            app.Database.ExecuteSqlInterpolatedAsync($"UPDATE identity.audit_entries SET action = 'tampered' WHERE id = {entry.Id}", Ct));
        update.SqlState.ShouldBe(PostgresErrorCodes.InsufficientPrivilege);
        var delete = await Should.ThrowAsync<PostgresException>(() =>
            app.Database.ExecuteSqlInterpolatedAsync($"DELETE FROM identity.audit_entries WHERE id = {entry.Id}", Ct));
        delete.SqlState.ShouldBe(PostgresErrorCodes.InsufficientPrivilege);
    }

    [Fact]
    public async Task Audit_migration_removes_mutation_grants_but_keeps_insert()
    {
        await using var owner = IdentityDbContext.Create(db.Owner);
        const string previousMigration = "20261204191042_Identity_Admins";
        await owner.GetService<IMigrator>().MigrateAsync(previousMigration, Ct);
        await owner.Database.ExecuteSqlRawAsync("GRANT UPDATE, DELETE, TRUNCATE ON TABLE identity.audit_entries TO dokoon_app", Ct);

        try
        {
            await owner.Database.MigrateAsync(Ct);
            await using var app = IdentityDbContext.Create(db.App);
            var entry = AuditEntry.Record(null, AuditActions.AdminCreated, "admin", "append-only", null, Now);
            app.AuditEntries.Add(entry);
            await app.SaveChangesAsync(Ct);

            var update = await Should.ThrowAsync<PostgresException>(() =>
                app.Database.ExecuteSqlInterpolatedAsync($"UPDATE identity.audit_entries SET action = 'tampered' WHERE id = {entry.Id}", Ct));
            var delete = await Should.ThrowAsync<PostgresException>(() =>
                app.Database.ExecuteSqlInterpolatedAsync($"DELETE FROM identity.audit_entries WHERE id = {entry.Id}", Ct));
            var truncate = await Should.ThrowAsync<PostgresException>(() =>
                app.Database.ExecuteSqlRawAsync("TRUNCATE TABLE identity.audit_entries", Ct));

            update.SqlState.ShouldBe(PostgresErrorCodes.InsufficientPrivilege);
            delete.SqlState.ShouldBe(PostgresErrorCodes.InsufficientPrivilege);
            truncate.SqlState.ShouldBe(PostgresErrorCodes.InsufficientPrivilege);
            (await app.AuditEntries.AsNoTracking().AnyAsync(row => row.Id == entry.Id, Ct)).ShouldBeTrue();
        }
        finally
        {
            await owner.Database.ExecuteSqlRawAsync("REVOKE UPDATE, DELETE, TRUNCATE ON TABLE identity.audit_entries FROM dokoon_app", Ct);
        }
    }

    [Fact]
    public async Task Set_password_token_works_once_and_expires_after_10_minutes()
    {
        var admin = await SeedAdminAsync();
        var tokens = new TokenService(Options.Create(new IdentityOptions { TokenHashKey = Key }));
        string once, late;
        await using (var ctx = IdentityDbContext.Create(db.App))
        {
            var setup = new AdminSetupTokens(ctx, tokens);
            once = await setup.IssueAsync(admin.Id, Now, Ct);
            late = await setup.IssueAsync(admin.Id, Now, Ct);
            await ctx.SaveChangesAsync(Ct);
        }

        await using var redeem = IdentityDbContext.Create(db.App);
        var store = new AdminSetupTokens(redeem, tokens);
        (await store.RedeemAsync(once, Now.AddMinutes(1), Ct)).ShouldBe(admin.Id);
        (await store.RedeemAsync(once, Now.AddMinutes(2), Ct)).ShouldBeNull();
        (await store.RedeemAsync(late, Now.Add(AdminPasswordPolicy.SetupTokenLifetime).AddSeconds(1), Ct)).ShouldBeNull();

        var stored = await redeem.Database.SqlQueryRaw<string>("SELECT token_hash AS \"Value\" FROM identity.admin_setup_tokens").ToListAsync(Ct);
        stored.ShouldNotContain(once);
    }

    [Fact]
    public async Task Permission_checker_follows_the_admin_behind_the_session_user()
    {
        var admin = await SeedAdminAsync(AdminPermissions.UsersView);
        var user = User.Register(PhoneNumber.Create(admin.Phone).Value, Now);
        var stranger = User.Register(NewPhone(), Now);
        await using (var ctx = IdentityDbContext.Create(db.App))
        {
            ctx.Users.AddRange(user, stranger);
            await ctx.SaveChangesAsync(Ct);
        }

        await using var read = IdentityDbContext.Create(db.App);
        var checker = new AdminPermissionChecker(read);
        (await checker.HasAsync(user.Id, AdminPermissions.UsersView, Ct)).ShouldBeTrue();
        (await checker.HasAsync(user.Id, null, Ct)).ShouldBeTrue();
        (await checker.HasAsync(user.Id, AdminPermissions.AdminsManage, Ct)).ShouldBeFalse();
        (await checker.HasAsync(stranger.Id, null, Ct)).ShouldBeFalse();
    }

    private (ServiceProvider Services, AdminBootstrapper Bootstrapper) Bootstrapper(string? phone, string? password)
    {
        var services = new ServiceCollection();
        services.AddScoped(_ => IdentityDbContext.Create(db.App));
        services.AddScoped<IAdminUserRepository, AdminUserRepository>();
        services.AddScoped<IAuditLog, AuditLog>();
        services.AddSingleton<IPasswordHasher, Pbkdf2PasswordHasher>();
        var sp = services.BuildServiceProvider();
        var options = Options.Create(new AdminOptions { BootstrapPhone = phone, BootstrapPassword = password });
        return (sp, new AdminBootstrapper(sp.GetRequiredService<IServiceScopeFactory>(), options, TimeProvider.System, NullLogger<AdminBootstrapper>.Instance));
    }

    [Fact]
    public async Task Bootstrap_admin_is_created_only_when_no_admin_exists()
    {
        var phone = NewPhone();
        var (sp, bootstrapper) = Bootstrapper(phone.Value, BootstrapPassword);
        await using var _ = sp;

        (await bootstrapper.RunOnceAsync(Ct)).ShouldBeTrue();

        await using var read = IdentityDbContext.Create(db.App);
        var admin = await read.AdminUsers.SingleAsync(Ct);
        admin.Phone.ShouldBe(phone.Value);
        admin.Permissions.ShouldBe(AdminPermissions.All, ignoreOrder: true);
        admin.PasswordHash.ShouldNotBeNull();
        admin.PasswordHash.ShouldNotContain(BootstrapPassword);
        admin.PanelRole.ShouldBe(AdminRoles.Super); // no AdminPanel__Assignments needed to open the panel
        new Pbkdf2PasswordHasher().Verify(BootstrapPassword, admin.PasswordHash).ShouldBeTrue();
        (await read.AuditEntries.CountAsync(e => e.Action == AuditActions.AdminBootstrapped, Ct)).ShouldBe(1);
    }

    [Fact]
    public async Task An_earlier_bootstrap_admin_without_a_role_becomes_super_once()
    {
        var phone = NewPhone();
        await using (var seed = IdentityDbContext.Create(db.App))
        {
            seed.AdminUsers.Add(AdminUser.Create(phone, AdminPermissions.All, null, TimeProvider.System.GetUtcNow()).Value);
            await seed.SaveChangesAsync(Ct);
        }

        var (sp, bootstrapper) = Bootstrapper(phone.Value, BootstrapPassword);
        await using var _ = sp;
        (await bootstrapper.RunOnceAsync(Ct)).ShouldBeFalse();
        (await bootstrapper.RunOnceAsync(Ct)).ShouldBeFalse();

        await using var read = IdentityDbContext.Create(db.App);
        var admin = await read.AdminUsers.SingleAsync(Ct);
        admin.PanelRole.ShouldBe(AdminRoles.Super);
        admin.PasswordHash.ShouldBeNull(); // the password in the environment never replaces an account's own
        (await read.AuditEntries.CountAsync(e => e.Action == AuditActions.AdminBootstrapped, Ct)).ShouldBe(1);
    }

    [Fact]
    public async Task Bootstrap_env_is_ignored_once_an_admin_exists()
    {
        await SeedAdminAsync(AdminPermissions.UsersView);
        var (sp, bootstrapper) = Bootstrapper(NewPhone().Value, BootstrapPassword);
        await using var _ = sp;

        (await bootstrapper.RunOnceAsync(Ct)).ShouldBeFalse();

        await using var read = IdentityDbContext.Create(db.App);
        (await read.AdminUsers.CountAsync(Ct)).ShouldBe(1);
    }

    [Fact]
    public async Task Without_bootstrap_values_nothing_is_created()
    {
        var (sp, bootstrapper) = Bootstrapper(null, null);
        await using var _ = sp;

        (await bootstrapper.RunOnceAsync(Ct)).ShouldBeFalse();

        await using var read = IdentityDbContext.Create(db.App);
        (await read.AdminUsers.AnyAsync(Ct)).ShouldBeFalse();
    }

    [Fact]
    public async Task A_weak_bootstrap_password_fails_start_up()
    {
        var (sp, bootstrapper) = Bootstrapper(NewPhone().Value, "short");
        await using var _ = sp;

        await Should.ThrowAsync<InvalidOperationException>(() => bootstrapper.RunOnceAsync(Ct));
    }

    [Fact]
    public async Task Admin_session_expires_after_12_hours()
    {
        var session = Session.Start(Guid.NewGuid(), Audience.Admin, "a" + Guid.NewGuid().ToString("N"), "r" + Guid.NewGuid().ToString("N"), null, Now);

        (session.RefreshExpiresAt - Now).ShouldBeLessThanOrEqualTo(TimeSpan.FromHours(12));
        SessionPolicy.MaxFamilyLifetime(Audience.Admin).ShouldBe(TimeSpan.FromHours(12));
        await Task.CompletedTask;
    }
}
