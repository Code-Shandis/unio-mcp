# syntax=docker/dockerfile:1.7
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY src/backend/ src/backend/
RUN dotnet publish src/backend/UNIO.Api/UNIO.Api.csproj -c Release -o /out --no-self-contained /p:UseAppHost=false

# Chiseled: no shell, no package manager, non-root (uid 1654) by default.
FROM mcr.microsoft.com/dotnet/aspnet:10.0-noble-chiseled AS runtime
WORKDIR /app
COPY --from=build /out .
ENV ASPNETCORE_URLS=http://+:8080 DOTNET_EnableDiagnostics=0
EXPOSE 8080
USER app
HEALTHCHECK --interval=15s --timeout=5s --start-period=20s --retries=3 CMD ["dotnet", "UNIO.Api.dll", "--healthcheck"]
ENTRYPOINT ["dotnet", "UNIO.Api.dll"]
