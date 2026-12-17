# syntax=docker/dockerfile:1.7
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY src/backend/ src/backend/
RUN dotnet publish src/backend/UNIO.Workers/UNIO.Workers.csproj -c Release -o /out --no-self-contained /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0-noble-chiseled AS runtime
WORKDIR /app
COPY --from=build /out .
ENV ASPNETCORE_URLS=http://+:8082
EXPOSE 8082
USER app
ENTRYPOINT ["dotnet", "UNIO.Workers.dll"]
