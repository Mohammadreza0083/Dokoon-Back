using Dokoon.Modules.Identity.Domain.Admins;
using Dokoon.Modules.Identity.Domain.Users;

namespace Dokoon.Modules.Identity.Tests.Domain;

/// <summary>E3 T4 (B-14): the admin aggregate.</summary>
public sealed class AdminUserTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 4, 9, 0, 0, TimeSpan.Zero);
    private static readonly PhoneNumber Phone = PhoneNumber.Create("09121110000").Value;

    [Fact]
    public void A_new_admin_has_no_password_and_must_set_one()
    {
        var admin = AdminUser.Create(Phone, [AdminPermissions.UsersView], createdBy: null, Now).Value;

        admin.Phone.ShouldBe("09121110000");
        admin.PasswordHash.ShouldBeNull();
        admin.NeedsPassword.ShouldBeTrue();
        admin.IsActive.ShouldBeTrue();
        admin.CreatedAt.ShouldBe(Now);
    }

    [Fact]
    public void Unknown_permissions_are_refused()
    {
        var result = AdminUser.Create(Phone, ["orders.refund-everything"], null, Now);

        result.IsFailure.ShouldBeTrue();
        result.Error.ShouldBe(AdminErrors.PermissionUnknown);
    }

    [Fact]
    public void Duplicate_permissions_collapse_and_has_checks_exact_names()
    {
        var admin = AdminUser.Create(Phone, [AdminPermissions.UsersBan, AdminPermissions.UsersBan], Guid.NewGuid(), Now).Value;

        admin.Permissions.ShouldBe([AdminPermissions.UsersBan]);
        admin.Has(AdminPermissions.UsersBan).ShouldBeTrue();
        admin.Has(AdminPermissions.AdminsManage).ShouldBeFalse();
    }

    [Fact]
    public void Setting_the_password_hash_records_when()
    {
        var admin = AdminUser.Create(Phone, [], null, Now).Value;

        admin.SetPasswordHash("v1$600000$salt$hash", Now.AddMinutes(1));

        admin.NeedsPassword.ShouldBeFalse();
        admin.PasswordHash.ShouldBe("v1$600000$salt$hash");
        admin.PasswordChangedAt.ShouldBe(Now.AddMinutes(1));
    }

    [Fact]
    public void A_deactivated_admin_has_no_permission()
    {
        var admin = AdminUser.Create(Phone, [AdminPermissions.AdminsManage], null, Now).Value;

        admin.Deactivate();

        admin.IsActive.ShouldBeFalse();
        admin.Has(AdminPermissions.AdminsManage).ShouldBeFalse();
    }

    [Fact]
    public void Audit_entries_keep_what_was_given()
    {
        var actor = Guid.NewGuid();

        var entry = AuditEntry.Record(actor, AuditActions.AdminCreated, "admin", "42", null, Now);

        entry.Id.ShouldNotBe(Guid.Empty);
        entry.ActorId.ShouldBe(actor);
        entry.Action.ShouldBe(AuditActions.AdminCreated);
        entry.TargetType.ShouldBe("admin");
        entry.TargetId.ShouldBe("42");
        entry.OccurredAt.ShouldBe(Now);
    }
}
