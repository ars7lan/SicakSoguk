FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY src/SicakSoguk.Api/SicakSoguk.Api.csproj src/SicakSoguk.Api/
COPY src/SicakSoguk.Shared/SicakSoguk.Shared.csproj src/SicakSoguk.Shared/
RUN dotnet restore src/SicakSoguk.Api/SicakSoguk.Api.csproj

COPY src/SicakSoguk.Api/ src/SicakSoguk.Api/
COPY src/SicakSoguk.Shared/ src/SicakSoguk.Shared/
RUN dotnet publish src/SicakSoguk.Api/SicakSoguk.Api.csproj \
    -c Release \
    -o /app/publish \
    --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app

ENV ASPNETCORE_URLS=http://+:8080
ENV ASPNETCORE_ENVIRONMENT=Production
EXPOSE 8080

COPY --from=build /app/publish .
USER $APP_UID

ENTRYPOINT ["dotnet", "SicakSoguk.Api.dll"]
