using Dokoon.Modules.Catalog.Domain.Menu;

namespace Dokoon.Modules.Catalog.Tests.Domain;

/// <summary>E4 T6 (B-26): a food photo goes through admin review.</summary>
public sealed class FoodPhotoTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 7, 9, 0, 0, TimeSpan.Zero);
    private const string Url = "https://media.loghmechiapp.ir/dokoon/public/a/640.webp";

    private static Food New() => Food.Create(Ids.New(), new FoodDetails("Pizza", null, 200_000, Ids.New(), null, true), null, null, Now).Value;

    [Fact]
    public void A_submitted_photo_is_pending()
    {
        var f = New();
        var upload = Ids.New();

        f.SubmitPhoto(upload, Now.AddMinutes(1));

        f.PhotoStatus.ShouldBe(PhotoStatus.Pending);
        f.PendingPhotoUploadId.ShouldBe(upload);
        f.PhotoUrl.ShouldBeNull();
        f.UpdatedAt.ShouldBe(Now.AddMinutes(1));
    }

    [Fact]
    public void Approving_publishes_the_url_and_clears_the_pending_upload()
    {
        var f = New();
        f.SubmitPhoto(Ids.New(), Now);

        f.ApprovePhoto(Url, Now).IsSuccess.ShouldBeTrue();

        (f.PhotoStatus, f.PhotoUrl, f.PendingPhotoUploadId, f.PhotoRejectReason).ShouldBe((PhotoStatus.Approved, Url, (Guid?)null, (string?)null));
    }

    [Fact]
    public void A_new_photo_replaces_the_pending_one_and_keeps_the_approved_url()
    {
        var f = New();
        f.SubmitPhoto(Ids.New(), Now);
        f.ApprovePhoto(Url, Now);
        var second = Ids.New();
        var third = Ids.New();

        f.SubmitPhoto(second, Now);
        f.SubmitPhoto(third, Now);

        f.PhotoStatus.ShouldBe(PhotoStatus.Pending);
        f.PendingPhotoUploadId.ShouldBe(third);
        f.PhotoUrl.ShouldBe(Url);
    }

    [Fact]
    public void Rejecting_keeps_the_trimmed_reason_and_the_older_approved_url()
    {
        var f = New();
        f.SubmitPhoto(Ids.New(), Now);
        f.ApprovePhoto(Url, Now);
        f.SubmitPhoto(Ids.New(), Now);

        f.RejectPhoto("  blurry  ", Now).IsSuccess.ShouldBeTrue();

        (f.PhotoStatus, f.PhotoRejectReason, f.PendingPhotoUploadId, f.PhotoUrl).ShouldBe((PhotoStatus.Rejected, "blurry", (Guid?)null, Url));
    }

    [Fact]
    public void A_new_submission_after_rejection_clears_the_reason()
    {
        var f = New();
        f.SubmitPhoto(Ids.New(), Now);
        f.RejectPhoto("blurry", Now);

        f.SubmitPhoto(Ids.New(), Now);

        f.PhotoRejectReason.ShouldBeNull();
        f.PhotoStatus.ShouldBe(PhotoStatus.Pending);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void An_empty_reject_reason_is_invalid(string reason)
    {
        var f = New();
        f.SubmitPhoto(Ids.New(), Now);

        f.RejectPhoto(reason, Now).IsFailure.ShouldBeTrue();
        f.PhotoStatus.ShouldBe(PhotoStatus.Pending);
    }

    [Fact]
    public void A_reject_reason_over_200_is_invalid()
    {
        var f = New();
        f.SubmitPhoto(Ids.New(), Now);

        f.RejectPhoto(new string('x', 201), Now).IsFailure.ShouldBeTrue();
    }

    [Fact]
    public void Nothing_pending_is_photo_not_pending()
    {
        var f = New();

        f.ApprovePhoto(Url, Now).Error.Code.ShouldBe("PHOTO_NOT_PENDING");
        f.RejectPhoto("blurry", Now).Error.Code.ShouldBe("PHOTO_NOT_PENDING");

        f.SubmitPhoto(Ids.New(), Now);
        f.ApprovePhoto(Url, Now);
        f.ApprovePhoto(Url, Now).Error.Code.ShouldBe("PHOTO_NOT_PENDING");
    }
}
