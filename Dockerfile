# Build stage: restore first (cached while only code changes), then publish the API.
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY BookshopApp.Api/BookshopApp.Api.csproj BookshopApp.Api/
COPY BookshopApp.Services/BookshopApp.Services.csproj BookshopApp.Services/
COPY BookshopApp.Repository/BookshopApp.Repository.csproj BookshopApp.Repository/
RUN dotnet restore BookshopApp.Api/BookshopApp.Api.csproj

COPY BookshopApp.Api/ BookshopApp.Api/
COPY BookshopApp.Services/ BookshopApp.Services/
COPY BookshopApp.Repository/ BookshopApp.Repository/
RUN dotnet publish BookshopApp.Api/BookshopApp.Api.csproj -c Release -o /app/publish --no-restore

# Runtime stage: runs as the image's non-root "app" user and listens on 8080.
FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
WORKDIR /app

# Data Protection keys go here; mount a volume on it so sign-ins survive restarts.
# Created up front so a new named volume is owned by the "app" user.
RUN mkdir -p /app/keys && chown app:app /app/keys

COPY --from=build /app/publish .

# FORWARDEDHEADERS_ENABLED: TLS ends at the reverse proxy; trust its X-Forwarded-For/-Proto
# so the app knows requests were https.
ENV ASPNETCORE_HTTP_PORTS=8080 \
    ASPNETCORE_FORWARDEDHEADERS_ENABLED=true \
    DataProtection__KeysPath=/app/keys \
    Database__MigrateOnStartup=true

USER app
EXPOSE 8080
ENTRYPOINT ["dotnet", "BookshopApp.Api.dll"]
