# Build context is backend/ - see explain/02-aws-deployment-map.md, Phase 6.
# Multi-stage: the final image ships only the published app + the ASP.NET
# runtime (~200 MB), not the SDK (~800 MB).

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

# Copy csproj files first (and the shared build props) so `dotnet restore`
# is cached in its own layer - it only reruns when a dependency changes,
# not on every source-code edit.
COPY Directory.Build.props Directory.Packages.props global.json ./
COPY src/WealthBank.Domain/WealthBank.Domain.csproj src/WealthBank.Domain/
COPY src/WealthBank.Application/WealthBank.Application.csproj src/WealthBank.Application/
COPY src/WealthBank.Infrastructure/WealthBank.Infrastructure.csproj src/WealthBank.Infrastructure/
COPY src/WealthBank.Api/WealthBank.Api.csproj src/WealthBank.Api/
RUN dotnet restore src/WealthBank.Api/WealthBank.Api.csproj

COPY src/ src/
RUN dotnet publish src/WealthBank.Api/WealthBank.Api.csproj \
    -c Release -o /app/publish --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app

# Non-root: if the app is ever compromised, the attacker doesn't get root
# inside the container.
RUN useradd --no-create-home --shell /usr/sbin/nologin appuser
USER appuser

COPY --from=build /app/publish .

ENV ASPNETCORE_URLS=http://+:8080
EXPOSE 8080

ENTRYPOINT ["dotnet", "WealthBank.Api.dll"]
