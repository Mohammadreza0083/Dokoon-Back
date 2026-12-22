using Dokoon.Modules.Media.Contracts;
using Dokoon.Modules.Support.Application;
using Dokoon.Modules.Support.Domain;
using NSubstitute;
using Dokoon.SharedKernel;

namespace Dokoon.Modules.Support.Tests;

public sealed class TicketAttachmentTests
{
    [Fact]
    public async Task Private_uploads_require_matching_ownership_purpose_and_size()
    {
        var owner = Ids.New();
        var id = Ids.New();
        var ct = TestContext.Current.CancellationToken;
        var uploads = Substitute.For<IUploadQuery>();
        var settings = Substitute.For<ISupportSettings>();
        settings.ReadAsync(ct).Returns(SupportOptions.Defaults());
        var files = new TicketAttachments(uploads, settings);
        var message = new TicketMessage(Ids.New(), Ids.New(), "me", "Photo", DateTimeOffset.UnixEpoch);
        var image = new UploadInfo(id, "private", "image/jpeg", 1200, true);
        uploads.GetOwnedAsync(id, owner, ct).Returns(image with { ForTicket = false }, image with { Bytes = 6000000 }, image);
        (await files.BindAsync(message, Ids.New(), [id], ct)).IsFailure.ShouldBeTrue();
        (await files.BindAsync(message, owner, [id], ct)).IsFailure.ShouldBeTrue();
        (await files.BindAsync(message, owner, [id], ct)).IsFailure.ShouldBeTrue();
        message.AttachmentOwnerId.ShouldBeNull();
        (await files.BindAsync(message, owner, [id], ct)).IsSuccess.ShouldBeTrue();
        message.AttachmentOwnerId.ShouldBe(owner);
    }

    [Fact]
    public void Message_allows_distinct_files_but_not_duplicates()
    {
        var id = Ids.New();
        var command = new SendMessageCommand(new(Ids.New(), "CUSTOMER"), Ids.New(), "Photo", [id]);
        var validator = new SendMessageValidator();
        validator.Validate(command).IsValid.ShouldBeTrue();
        validator.Validate(command with { AttachmentIds = [id, id] }).IsValid.ShouldBeFalse();
    }
}
