using Dokoon.Modules.Identity.Domain.Users;

namespace Dokoon.Modules.Identity.Tests.Domain;

/// <summary>E3 T1: suspension, reinstatement and deletion of a user.</summary>
public sealed class UserLifecycleTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 4, 10, 0, 0, TimeSpan.Zero);

    private static User NewUser() => User.Register(PhoneNumber.Create("09121234567").Value, Now);

    [Fact]
    public void Reinstating_a_suspended_user_makes_them_active_again()
    {
        var user = NewUser();
        user.Suspend();

        user.Reinstate();

        user.Status.ShouldBe(UserStatus.Active);
        user.IsActive.ShouldBeTrue();
    }

    [Fact]
    public void Reinstating_an_active_user_changes_nothing()
    {
        var user = NewUser();

        user.Reinstate();

        user.Status.ShouldBe(UserStatus.Active);
    }

    [Fact]
    public void Deleting_marks_the_user_deleted_and_inactive_and_keeps_the_phone()
    {
        var user = NewUser();

        user.Delete(Now.AddDays(3));

        user.Status.ShouldBe(UserStatus.Deleted);
        user.IsActive.ShouldBeFalse();
        user.DeletedAt.ShouldBe(Now.AddDays(3));
        user.Phone.ShouldBe("09121234567");
    }

    [Fact]
    public void Deleting_twice_keeps_the_first_time()
    {
        var user = NewUser();
        user.Delete(Now.AddDays(1));

        user.Delete(Now.AddDays(2));

        user.DeletedAt.ShouldBe(Now.AddDays(1));
    }

    [Fact]
    public void A_suspended_user_can_be_deleted()
    {
        var user = NewUser();
        user.Suspend();

        user.Delete(Now);

        user.Status.ShouldBe(UserStatus.Deleted);
    }

    [Fact]
    public void A_deleted_user_cannot_be_reinstated_or_suspended_back()
    {
        var user = NewUser();
        user.Delete(Now);

        user.Reinstate();
        user.Suspend();

        user.Status.ShouldBe(UserStatus.Deleted);
        user.IsActive.ShouldBeFalse();
    }
}
