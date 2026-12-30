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

# Runtime stage: runs as the image's non-root "app" user and listens on 8080 (Cloud Run's default port).
# Sign-in (Data Protection) keys are stored in Postgres, so the container needs no volume.
FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
WORKDIR /app

COPY --from=build /app/publish .

# FORWARDEDHEADERS_ENABLED: TLS ends at the reverse proxy; trust its X-Forwarded-For/-Proto
# so the app knows requests were https.
ENV ASPNETCORE_HTTP_PORTS=8080 \
    ASPNETCORE_FORWARDEDHEADERS_ENABLED=true \
    Database__MigrateOnStartup=true

USER app
EXPOSE 8080
ENTRYPOINT ["dotnet", "BookshopApp.Api.dll"]
