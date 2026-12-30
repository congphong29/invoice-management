# Build (DDD / N-layer: Domain -> Application -> Infrastructure -> Api)
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY InvoiceApp.Domain/InvoiceApp.Domain.csproj InvoiceApp.Domain/
COPY InvoiceApp.Application/InvoiceApp.Application.csproj InvoiceApp.Application/
COPY InvoiceApp.Infrastructure/InvoiceApp.Infrastructure.csproj InvoiceApp.Infrastructure/
COPY InvoiceApp.Api/InvoiceApp.Api.csproj InvoiceApp.Api/
RUN dotnet restore InvoiceApp.Api/InvoiceApp.Api.csproj
COPY . .
RUN dotnet publish InvoiceApp.Api/InvoiceApp.Api.csproj -c Release -o /app --no-restore

# Runtime
FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app
COPY --from=build /app .
# SQLite + uploads live in /app; on the Render free tier the disk is
# ephemeral (lost on redeploy/restart). Fine for a demo; production should
# use Postgres + object storage.
ENV ASPNETCORE_ENVIRONMENT=Production
ENTRYPOINT ["dotnet", "InvoiceApp.Api.dll"]
