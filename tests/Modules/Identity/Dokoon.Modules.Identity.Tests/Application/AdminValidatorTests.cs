using Dokoon.Modules.Identity.Application.Admins;
using Dokoon.Modules.Identity.Domain.Admins;

namespace Dokoon.Modules.Identity.Tests.Application;

/// <summary>E3 T4: request shape of the admin commands (real validators, green).</summary>
public sealed class AdminValidatorTests
{
    [Theory]
    [InlineData("short")]
    [InlineData("eleven-char")]
    public void A_new_password_under_12_characters_is_refused(string password)
        => new SetAdminPasswordCommandValidator().Validate(new SetAdminPasswordCommand("token", password, null)).IsValid.ShouldBeFalse();

    [Fact]
    public void A_12_character_password_is_accepted()
        => new SetAdminPasswordCommandValidator().Validate(new SetAdminPasswordCommand("token", "twelve-chars", null)).IsValid.ShouldBeTrue();

    [Fact]
    public void A_password_over_128_characters_is_refused()
        => new SetAdminPasswordCommandValidator().Validate(new SetAdminPasswordCommand("token", new string('a', 129), null)).IsValid.ShouldBeFalse();

    [Fact]
    public void The_new_password_must_differ_from_the_current_one()
        => new ChangeAdminPasswordCommandValidator()
            .Validate(new ChangeAdminPasswordCommand(Guid.NewGuid(), Guid.NewGuid(), "4821", "same-password-1", "same-password-1"))
            .IsValid.ShouldBeFalse();

    [Fact]
    public void Unknown_role_names_are_refused_up_front()
        => new CreateAdminCommandValidator().Validate(Create() with { Role = "everything" }).IsValid.ShouldBeFalse();

    [Fact]
    public void Known_roles_with_a_matching_city_pass()
    {
        new CreateAdminCommandValidator().Validate(Create()).IsValid.ShouldBeTrue();
        new CreateAdminCommandValidator().Validate(Create() with { Role = "city", CityId = Guid.NewGuid() }).IsValid.ShouldBeTrue();
        new CreateAdminCommandValidator().Validate(Create() with { Role = "city" }).IsValid.ShouldBeFalse();
        new CreateAdminCommandValidator().Validate(Create() with { CityId = Guid.NewGuid() }).IsValid.ShouldBeFalse();
    }

    private static CreateAdminCommand Create()
        => new(Guid.NewGuid(), "Operator", "09121110000", "operator@example.test", "super", null, "A long enough reason", "secret-value-1", "");

    [Fact]
    public void Sign_in_needs_a_code()
        => new AdminSignInCommandValidator().Validate(new AdminSignInCommand("09121110000", "", "password", null)).IsValid.ShouldBeFalse();

    [Fact]
    public void Admin_commands_never_print_secrets()
    {
        new AdminSignInCommand("09121110000", "4821", "secret-value-1", null).ToString().ShouldNotContain("secret-value-1");
        new AdminSignInCommand("09121110000", "4821", "secret-value-1", null).ToString().ShouldNotContain("09121110000");
        Create().ToString().ShouldNotContain("secret-value-1");
        Create().ToString().ShouldNotContain("09121110000");
        new SetAdminPasswordCommand("tok-123", "secret-value-1", null).ToString().ShouldNotContain("tok-123");
        new ChangeAdminPasswordCommand(Guid.NewGuid(), Guid.NewGuid(), "4821", "secret-value-1", "secret-value-2").ToString().ShouldNotContain("secret-value");
    }

    [Fact]
    public void Create_admin_requires_admins_manage_and_change_password_any_admin()
    {
        Create().Permission.ShouldBe(AdminPermissions.AdminsManage);
        new ChangeAdminPasswordCommand(Guid.NewGuid(), Guid.NewGuid(), "", "", "").Permission.ShouldBeNull();
    }
}
