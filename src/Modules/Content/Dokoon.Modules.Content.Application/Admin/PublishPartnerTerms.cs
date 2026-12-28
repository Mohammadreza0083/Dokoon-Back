using Dokoon.BuildingBlocks.Application.Security;
using Dokoon.Modules.Content.Application.Abstractions;
using Dokoon.Modules.Content.Contracts;
using Dokoon.Modules.Content.Domain;
using Dokoon.Modules.Identity.Contracts;
using Dokoon.SharedKernel;
using FluentValidation;
using Mediator;

namespace Dokoon.Modules.Content.Application.Admin;

public sealed record PublishPartnerTermsInput(string? Title, string? Body, string? Reason, string? Password)
{
    public override string ToString() => nameof(PublishPartnerTermsInput);
}

public sealed record PublishPartnerTermsCommand(Guid ActorUserId, PublishPartnerTermsInput Input) : ICommand<Result<PageView>>, IAdminRequest
{
    public string Permission => ContentAdminPolicy.Manage;
    public override string ToString() => nameof(PublishPartnerTermsCommand);
}

public sealed class PublishPartnerTermsValidator : AbstractValidator<PublishPartnerTermsCommand>
{
    public PublishPartnerTermsValidator()
    {
        RuleFor(command => command.ActorUserId).NotEmpty();
        RuleFor(command => command.Input.Title).NotEmpty().MaximumLength(ContentPage.MaxTitleLength);
        RuleFor(command => command.Input.Body).NotEmpty().MaximumLength(IPartnerTerms.MaxBodyLength);
        RuleFor(command => command.Input.Reason).NotEmpty().MaximumLength(500)
            .Must(reason => reason?.Trim().Length >= 10);
        RuleFor(command => command.Input.Password).NotEmpty().MaximumLength(128);
    }
}

public sealed class PublishPartnerTermsHandler(IAdminCityScope scopes, IAdminRiskConfirmation confirmation, IAdminContentStore store,
    IAdminAuditLog audit, TimeProvider clock) : ICommandHandler<PublishPartnerTermsCommand, Result<PageView>>
{
    public async ValueTask<Result<PageView>> Handle(PublishPartnerTermsCommand command, CancellationToken cancellationToken)
    {
        if (await scopes.GetAsync(command.ActorUserId, cancellationToken) is not { CityId: null })
        {
            return CommonErrors.Forbidden;
        }

        var input = command.Input;
        var confirmed = await confirmation.VerifyAsync(command.ActorUserId, input.Password!, cancellationToken);
        if (confirmed.IsFailure)
        {
            return confirmed.Error;
        }

        await store.LockAsync(cancellationToken);
        var previous = await store.PagesAsync(ContentKey.PartnerTerms, cancellationToken);
        foreach (var version in previous.Where(page => page.IsPublished))
        {
            version.Unpublish();
        }

        var page = ContentPage.Draft(ContentKey.PartnerTerms, input.Title!, input.Body!, Ids.New().ToString("N"));
        page.Publish(clock.GetUtcNow());
        store.Add(page);
        await audit.WriteAsync(command.ActorUserId, "partner_terms_published", page.Version, cancellationToken);
        return new PageView(page.Title, page.Body, page.Version);
    }
}
