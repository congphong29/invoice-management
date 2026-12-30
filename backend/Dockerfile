# Build
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY InvoiceApp.Api/InvoiceApp.Api.csproj InvoiceApp.Api/
RUN dotnet restore InvoiceApp.Api/InvoiceApp.Api.csproj
COPY InvoiceApp.Api/ InvoiceApp.Api/
RUN dotnet publish InvoiceApp.Api/InvoiceApp.Api.csproj -c Release -o /app --no-restore

# Runtime
FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app
COPY --from=build /app .
# SQLite + uploads nằm trong /app; trên Render free disk là ephemeral
# (mất khi redeploy/restart) — demo ok, production nên dùng Postgres + object storage.
ENV ASPNETCORE_ENVIRONMENT=Production
ENTRYPOINT ["dotnet", "InvoiceApp.Api.dll"]
