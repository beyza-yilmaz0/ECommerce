# Build stage
FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
WORKDIR /src

# Copy solution and project files first for layer caching
COPY ECommerce.sln .
COPY src/ECommerce.Domain/ECommerce.Domain.csproj src/ECommerce.Domain/
COPY src/ECommerce.Application/ECommerce.Application.csproj src/ECommerce.Application/
COPY src/ECommerce.Infrastructure/ECommerce.Infrastructure.csproj src/ECommerce.Infrastructure/
COPY src/ECommerce.API/ECommerce.API.csproj src/ECommerce.API/
COPY tests/ECommerce.UnitTests/ECommerce.UnitTests.csproj tests/ECommerce.UnitTests/
COPY tests/ECommerce.IntegrationTests/ECommerce.IntegrationTests.csproj tests/ECommerce.IntegrationTests/

RUN dotnet restore

# Copy everything else and build
COPY . .
RUN dotnet build -c Release --no-restore

# Test stage (optional, can be run separately)
FROM build AS test
RUN dotnet test -c Release --no-build --verbosity normal \
    --collect:"XPlat Code Coverage" \
    --results-directory /testresults \
    /p:CollectCoverage=true \
    /p:CoverletOutputFormat=cobertura

# Publish stage
FROM build AS publish
RUN dotnet publish src/ECommerce.API/ECommerce.API.csproj -c Release -o /app/publish --no-build

# Runtime stage
FROM mcr.microsoft.com/dotnet/aspnet:8.0 AS runtime
WORKDIR /app

# Create non-root user for security
RUN adduser --disabled-password --gecos '' appuser
USER appuser

COPY --from=publish /app/publish .

EXPOSE 8080
ENV ASPNETCORE_URLS=http://+:8080
ENV ASPNETCORE_ENVIRONMENT=Production

HEALTHCHECK --interval=30s --timeout=10s --start-period=5s --retries=3 \
    CMD curl -f http://localhost:8080/health/live || exit 1

ENTRYPOINT ["dotnet", "ECommerce.API.dll"]
