using Dokoon.BuildingBlocks.Application.Security;
using Dokoon.Modules.Content.Contracts;
using Dokoon.Modules.Geo.Contracts;
using Dokoon.Modules.Identity.Contracts;
using Dokoon.Modules.Media.Contracts;
using Dokoon.Modules.Onboarding.Application.Abstractions;
using Dokoon.Modules.Onboarding.Application.Admin;
using Dokoon.Modules.Onboarding.Application.Registration;
using Dokoon.Modules.Onboarding.Domain;

namespace Dokoon.Modules.Onboarding.Tests;

public sealed class AdminRegistrationTests
{
    [Fact]
    public async Task Shared_queue_accepts_courier_registrations()
    {
        var query = new ListRegistrationsQuery(Ids.New(), null, "COURIER", "PENDING", null, 1, 20);
        var result = await new ListRegistrationsQueryValidator().ValidateAsync(query, TestContext.Current.CancellationToken);

        result.IsValid.ShouldBeTrue();
    }

    [Theory]
    [InlineData(null, false)]
    [InlineData("   short   ", false)]
    [InlineData("   Open a new fleet   ", true)]
    public async Task Fleet_creation_requires_a_trimmed_reason(string? reason, bool valid)
    {
        var input = new AdminFleetInput(Ids.New(), "Fleet name", "taxi", "+989121234567", "fixture-password", reason);
        var result = await new CreateAdminFleetValidator().ValidateAsync(new CreateAdminFleet(Ids.New(), input),
            TestContext.Current.CancellationToken);

        result.IsValid.ShouldBe(valid);
    }

    [Fact]
    public async Task Courier_decision_without_a_city_stays_pending_and_does_not_audit_approval()
    {
        var ct = TestContext.Current.CancellationToken;
        var now = DateTimeOffset.UnixEpoch;
        var courier = PendingCourier(now);
        var audit = Substitute.For<IAdminAuditLog>();
        var reviewer = new IndependentCourierReviewer(Substitute.For<IAdminCourierStore>(), Substitute.For<IPartnerDocTypes>(),
            Substitute.For<ICityDirectory>(), audit, new FixedClock(now));

        var result = await reviewer.DecideAsync(courier, Ids.New(), new CourierReviewInput(true, null, null), ct);

        result.Error.Code.ShouldBe("COURIER_CITY_REQUIRED");
        courier.Status.ShouldBe(CourierStatus.Pending);
        audit.ReceivedCalls().ShouldBeEmpty();
    }

    [Fact]
    public async Task Courier_approval_requires_a_current_approved_document_and_audits_once()
    {
        var ct = TestContext.Current.CancellationToken;
        var now = new DateTimeOffset(2026, 12, 10, 12, 0, 0, TimeSpan.Zero);
        var courier = PendingCourier(now);
        var city = Ids.New();
        var actor = Ids.New();
        var kind = Ids.New();
        var cities = Substitute.For<ICityDirectory>();
        cities.IsActiveAsync(city, ct).Returns(true);
        var documents = Substitute.For<IAdminCourierStore>();
        var document = PartnerDocument.Submit(courier.UserId, DocumentOwner.Courier, kind, Ids.New(), now);
        document.Approve(new DateOnly(2026, 12, 9));
        documents.DocumentsAsync(courier.UserId, ct).Returns(new[] { document });
        var types = Substitute.For<IPartnerDocTypes>();
        types.ActiveAsync(PartnerKind.Courier, ct).Returns(new[]
        {
            new PartnerDocType(kind, "license", "License", null, true, "registration", ["image/jpeg"], 5),
        });
        var audit = Substitute.For<IAdminAuditLog>();
        var reviewer = new IndependentCourierReviewer(documents, types, cities, audit, new FixedClock(now));
        var input = new CourierReviewInput(true, city, null);

        var expired = await reviewer.DecideAsync(courier, actor, input, ct);
        expired.Error.Code.ShouldBe("DOCUMENTS_INCOMPLETE");
        courier.Status.ShouldBe(CourierStatus.Pending);
        audit.ReceivedCalls().ShouldBeEmpty();

        document.Approve(new DateOnly(2026, 12, 10));
        (await reviewer.DecideAsync(courier, actor, input, ct)).IsSuccess.ShouldBeTrue();
        (await reviewer.DecideAsync(courier, actor, input, ct)).IsFailure.ShouldBeTrue();
        courier.Status.ShouldBe(CourierStatus.Approved);
        courier.CityId.ShouldBe(city);
        await audit.Received(1).WriteAsync(actor, "courier.approved", courier.Id.ToString(), ct);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task List_uses_the_assigned_city_for_city_admins_and_the_filter_for_super_admins(bool super)
    {
        var ct = TestContext.Current.CancellationToken;
        var actor = Ids.New();
        var assignedCity = Ids.New();
        var requestedCity = Ids.New();
        var expectedCity = super ? requestedCity : assignedCity;
        var scopes = Substitute.For<IAdminCityScope>();
        scopes.GetAsync(actor, ct).Returns(new AdminCityScope(super ? null : assignedCity));
        var store = Substitute.For<IAdminRestaurantApplications>();
        store.ListAsync(expectedCity, RestaurantApplicationStatus.Pending, null, 0, 20, ct)
            .Returns((0, Array.Empty<RestaurantApplication>()));
        var handler = CreateHandler(scopes, store);

        var result = await handler.Handle(new ListRegistrationsQuery(actor, requestedCity, "RESTAURANT", "PENDING", null, 1, 20), ct);

        result.IsSuccess.ShouldBeTrue();
        await store.Received(1).ListAsync(expectedCity, RestaurantApplicationStatus.Pending, null, 0, 20, ct);
        if (!super)
        {
            await store.DidNotReceive().ListAsync(requestedCity, RestaurantApplicationStatus.Pending, null, 0, 20, ct);
        }
    }

    [Fact]
    public async Task Actor_without_a_trusted_city_scope_cannot_list_registrations()
    {
        var ct = TestContext.Current.CancellationToken;
        var actor = Ids.New();
        var scopes = Substitute.For<IAdminCityScope>();
        var store = Substitute.For<IAdminRestaurantApplications>();
        var handler = CreateHandler(scopes, store);

        var result = await handler.Handle(new ListRegistrationsQuery(actor, Ids.New(), "RESTAURANT", "PENDING", null, 1, 20), ct);

        result.Error.ShouldBe(CommonErrors.Forbidden);
        store.ReceivedCalls().ShouldBeEmpty();
    }

    [Fact]
    public async Task Courier_document_link_checks_city_and_upload_owner_and_audits_only_success()
    {
        var ct = TestContext.Current.CancellationToken;
        var now = DateTimeOffset.UnixEpoch;
        var actor = Ids.New();
        var city = Ids.New();
        var courier = PendingCourier(now);
        courier.AssignCity(city);
        var typeId = Ids.New();
        var uploadId = Ids.New();
        var scopes = Substitute.For<IAdminCityScope>();
        scopes.GetAsync(actor, ct).Returns(new AdminCityScope(city));
        var reviews = Substitute.For<IAdminCourierReviewStore>();
        reviews.FindRegistrationAsync(courier.Id, city, false, ct).Returns(courier);
        var types = Substitute.For<IPartnerDocTypes>();
        types.ActiveAsync(PartnerKind.Courier, ct).Returns(new[]
        {
            new PartnerDocType(typeId, "license", "License", null, true, "registration", ["image/jpeg"], 5),
        });
        var stored = PartnerDocument.Submit(courier.UserId, DocumentOwner.Courier, typeId, uploadId, now);
        var documents = Substitute.For<IPartnerDocuments>();
        documents.FindAsync(courier.UserId, DocumentOwner.Courier, typeId, ct).Returns(stored);
        var uploads = Substitute.For<IUploadQuery>();
        var uri = new Uri("https://files.example.test/private");
        uploads.SignedUrlAsync(uploadId, courier.UserId, ct).Returns(uri);
        var audit = Substitute.For<IAdminAuditLog>();
        var clock = new FixedClock(now);
        var reviewer = new IndependentCourierReviewer(Substitute.For<IAdminCourierStore>(), types, Substitute.For<ICityDirectory>(), audit, clock);
        var handler = new RegistrationAdminHandler(scopes, Substitute.For<IAdminRestaurantApplications>(), documents, types, uploads,
            Substitute.For<IUserDirectory>(), Substitute.For<IPublicCityNames>(), audit, clock, reviews, reviewer,
            Substitute.For<IRestaurantTermsAcceptance>());

        var outside = await handler.Handle(new ViewRegistrationDocumentCommand(actor, Ids.New(), "license"), ct);
        outside.Error.ShouldBe(CommonErrors.NotFound);
        uploads.ReceivedCalls().ShouldBeEmpty();
        audit.ReceivedCalls().ShouldBeEmpty();

        var result = await handler.Handle(new ViewRegistrationDocumentCommand(actor, courier.Id, "license"), ct);
        result.Value.ShouldBe(new RegistrationDocumentUrl(uri.AbsoluteUri, now.AddMinutes(10)));
        await uploads.Received(1).SignedUrlAsync(uploadId, courier.UserId, ct);
        await audit.Received(1).WriteAsync(actor, "courier.registration.document.viewed", stored.Id.ToString(), ct);
    }

    private static RegistrationAdminHandler CreateHandler(IAdminCityScope scopes, IAdminRestaurantApplications store)
    {
        var types = Substitute.For<IPartnerDocTypes>();
        var audit = Substitute.For<IAdminAuditLog>();
        var reviewer = new IndependentCourierReviewer(Substitute.For<IAdminCourierStore>(), types, Substitute.For<ICityDirectory>(),
            audit, TimeProvider.System);
        return new(scopes, store, Substitute.For<IPartnerDocuments>(), types, Substitute.For<IUploadQuery>(),
            Substitute.For<IUserDirectory>(), Substitute.For<IPublicCityNames>(), audit, TimeProvider.System,
            Substitute.For<IAdminCourierReviewStore>(), reviewer, Substitute.For<IRestaurantTermsAcceptance>());
    }

    private static Courier PendingCourier(DateTimeOffset now) => Courier.RegisterIndependent(Ids.New(),
        new IndependentCourierRegistration("Test courier", NationalId.Create("1234567891").Value, "12\u062834567", VehicleType.Car,
            Sheba.Create("IR890000000000000012344567").Value), now).Value;

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
