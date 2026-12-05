# syntax=docker/dockerfile:1

# ---------- Build stage ----------
FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
WORKDIR /src

# Copy only the project files first so `dotnet restore` is cached.
COPY src/StoreManager.Domain/StoreManager.Domain.csproj src/StoreManager.Domain/
COPY src/StoreManager.Application/StoreManager.Application.csproj src/StoreManager.Application/
COPY src/StoreManager.Infrastructure/StoreManager.Infrastructure.csproj src/StoreManager.Infrastructure/
COPY src/StoreManager.Api/StoreManager.Api.csproj src/StoreManager.Api/
RUN dotnet restore src/StoreManager.Api/StoreManager.Api.csproj

COPY src/ src/
RUN dotnet publish src/StoreManager.Api/StoreManager.Api.csproj \
    -c Release -o /app/publish --no-restore

# ---------- Runtime stage ----------
FROM mcr.microsoft.com/dotnet/aspnet:8.0 AS final
WORKDIR /app
COPY --from=build /app/publish .
ENV ASPNETCORE_URLS=http://+:5000
EXPOSE 5000
ENTRYPOINT ["dotnet", "StoreManager.Api.dll"]
