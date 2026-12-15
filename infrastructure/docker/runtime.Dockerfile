# syntax=docker/dockerfile:1.7
# unio-runtime: Runtime plane host. Built and deployed independently of the Control plane images.
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY src/backend/ src/backend/
RUN dotnet publish src/backend/UNIO.Runtime.Host/UNIO.Runtime.Host.csproj -c Release -o /out --no-self-contained /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0-noble-chiseled AS runtime
WORKDIR /app
COPY --from=build /out .
ENV ASPNETCORE_URLS=http://+:8081 DOTNET_EnableDiagnostics=0
EXPOSE 8081
USER app
HEALTHCHECK --interval=15s --timeout=5s --start-period=20s --retries=3 CMD ["dotnet", "UNIO.Runtime.Host.dll", "--healthcheck"]
ENTRYPOINT ["dotnet", "UNIO.Runtime.Host.dll"]
