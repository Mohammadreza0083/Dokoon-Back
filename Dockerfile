# syntax=docker/dockerfile:1
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /repo
COPY global.json Directory.Build.props Directory.Packages.props dotnet-tools.json .editorconfig ./
COPY src ./src
RUN dotnet restore src/Bootstrapper/Dokoon.Api/Dokoon.Api.csproj
RUN dotnet publish src/Bootstrapper/Dokoon.Api/Dokoon.Api.csproj -c Release --no-restore -o /out/app /p:UseAppHost=false

# Migrations run as a separate, one-off step with the owner role: docker build --target migrations
RUN mkdir -p /out/keys
FROM build AS bundle
ARG TARGETARCH
# One self-contained bundle per module context: bundle <project> <startup> <context> <output>.
RUN dotnet tool restore \
 && rid=linux-$([ "$TARGETARCH" = arm64 ] && echo arm64 || echo x64) \
 && bundle() { dotnet ef migrations bundle --self-contained -r "$rid" -p "$1" -s "$2" -c "$3" -o "/out/$4"; } \
 && bundle src/BuildingBlocks/Dokoon.BuildingBlocks.Infrastructure src/BuildingBlocks/Dokoon.BuildingBlocks.Infrastructure PlatformDbContext efbundle-platform \
 && bundle src/Modules/Identity/Dokoon.Modules.Identity.Infrastructure src/Bootstrapper/Dokoon.Api IdentityDbContext efbundle-identity \
 && bundle src/Modules/Geo/Dokoon.Modules.Geo.Infrastructure src/Bootstrapper/Dokoon.Api GeoDbContext efbundle-geo \
 && bundle src/Modules/Content/Dokoon.Modules.Content.Infrastructure src/Bootstrapper/Dokoon.Api ContentDbContext efbundle-content \
 && bundle src/Modules/Media/Dokoon.Modules.Media.Infrastructure src/Bootstrapper/Dokoon.Api MediaDbContext efbundle-media \
 && bundle src/Modules/Customers/Dokoon.Modules.Customers.Infrastructure src/Bootstrapper/Dokoon.Api CustomersDbContext efbundle-customers \
 && bundle src/Modules/Catalog/Dokoon.Modules.Catalog.Infrastructure src/Bootstrapper/Dokoon.Api CatalogDbContext efbundle-catalog \
 && bundle src/Modules/Onboarding/Dokoon.Modules.Onboarding.Infrastructure src/Bootstrapper/Dokoon.Api OnboardingDbContext efbundle-onboarding \
 && bundle src/Modules/Ordering/Dokoon.Modules.Ordering.Infrastructure src/Bootstrapper/Dokoon.Api OrderingDbContext efbundle-ordering \
  && bundle src/Modules/Dispatch/Dokoon.Modules.Dispatch.Infrastructure src/Bootstrapper/Dokoon.Api DispatchDbContext efbundle-dispatch \
 && bundle src/Modules/Promotions/Dokoon.Modules.Promotions.Infrastructure src/Bootstrapper/Dokoon.Api PromotionsDbContext efbundle-promotions \
 && bundle src/Modules/Reviews/Dokoon.Modules.Reviews.Infrastructure src/Bootstrapper/Dokoon.Api ReviewsDbContext efbundle-reviews \
 && bundle src/Modules/Notifications/Dokoon.Modules.Notifications.Infrastructure src/Bootstrapper/Dokoon.Api NotificationsDbContext efbundle-notifications \
 && bundle src/Modules/Support/Dokoon.Modules.Support.Infrastructure src/Bootstrapper/Dokoon.Api SupportDbContext efbundle-support \
 && bundle src/Modules/Payments/Dokoon.Modules.Payments.Infrastructure src/Bootstrapper/Dokoon.Api PaymentsDbContext efbundle-payments \
 && bundle src/Modules/Finance/Dokoon.Modules.Finance.Infrastructure src/Bootstrapper/Dokoon.Api FinanceDbContext efbundle-finance

FROM mcr.microsoft.com/dotnet/aspnet:10.0-noble AS migrations
COPY --from=build /out/app /otp-jobs
WORKDIR /app
COPY --from=bundle /out/efbundle-platform /out/efbundle-identity /out/efbundle-geo /out/efbundle-content /out/efbundle-media /out/efbundle-customers /out/efbundle-catalog /out/efbundle-onboarding /out/efbundle-ordering /out/efbundle-dispatch /out/efbundle-promotions /out/efbundle-reviews /out/efbundle-notifications /out/efbundle-support /out/efbundle-payments /out/efbundle-finance ./
USER $APP_UID
# One bundle per module context, platform first. Reads Database__MigrationConnectionString from the environment.
ENTRYPOINT ["sh", "-c", "/app/efbundle-platform && /app/efbundle-identity && /app/efbundle-geo && /app/efbundle-content && /app/efbundle-media && /app/efbundle-customers && /app/efbundle-catalog && /app/efbundle-onboarding && /app/efbundle-ordering && /app/efbundle-dispatch && /app/efbundle-promotions && /app/efbundle-reviews && /app/efbundle-notifications && /app/efbundle-support && /app/efbundle-payments && /app/efbundle-finance && dotnet /otp-jobs/Dokoon.Api.dll --install-otp-jobs"]

FROM mcr.microsoft.com/dotnet/aspnet:10.0-noble-chiseled-extra AS final
WORKDIR /app
COPY --from=build /out/app .
COPY --from=build --chown=1654:1654 /out/keys/ /var/lib/dokoon/keys/
EXPOSE 8080
USER $APP_UID
ENTRYPOINT ["dotnet", "Dokoon.Api.dll"]
