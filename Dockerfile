# syntax=docker/dockerfile:1
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /repo
COPY global.json Directory.Build.props Directory.Packages.props dotnet-tools.json .editorconfig ./
COPY src ./src
RUN dotnet restore src/Bootstrapper/Dokoon.Api/Dokoon.Api.csproj
RUN dotnet publish src/Bootstrapper/Dokoon.Api/Dokoon.Api.csproj -c Release --no-restore -o /out/app /p:UseAppHost=false

# Migrations run as a separate, one-off step with the owner role: docker build --target migrations
FROM build AS bundle
ARG TARGETARCH
RUN dotnet tool restore \
 && dotnet ef migrations bundle --self-contained -r linux-$([ "$TARGETARCH" = arm64 ] && echo arm64 || echo x64) \
      -p src/BuildingBlocks/Dokoon.BuildingBlocks.Infrastructure -s src/BuildingBlocks/Dokoon.BuildingBlocks.Infrastructure \
      -c PlatformDbContext -o /out/efbundle-platform  && dotnet ef migrations bundle --self-contained -r linux-$([ "$TARGETARCH" = arm64 ] && echo arm64 || echo x64)       -p src/Modules/Identity/Dokoon.Modules.Identity.Infrastructure -s src/Bootstrapper/Dokoon.Api       -c IdentityDbContext -o /out/efbundle-identity

FROM mcr.microsoft.com/dotnet/aspnet:10.0-noble AS migrations
WORKDIR /app
COPY --from=bundle /out/efbundle-platform /out/efbundle-identity ./
USER $APP_UID
# One bundle per module context, platform first. Reads Database__MigrationConnectionString from the environment.
ENTRYPOINT ["sh", "-c", "/app/efbundle-platform && /app/efbundle-identity"]

FROM mcr.microsoft.com/dotnet/aspnet:10.0-noble-chiseled AS final
WORKDIR /app
COPY --from=build /out/app .
EXPOSE 8080
USER $APP_UID
ENTRYPOINT ["dotnet", "Dokoon.Api.dll"]
