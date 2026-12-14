FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY . .
RUN dotnet restore src/SicakSoguk.Api/SicakSoguk.Api.csproj
RUN dotnet publish src/SicakSoguk.Api/SicakSoguk.Api.csproj -c Release -o /app/publish --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app
COPY --from=build /app/publish .

ENV ASPNETCORE_ENVIRONMENT=Production
ENV ASPNETCORE_URLS=http://0.0.0.0:5170
EXPOSE 5170

ENTRYPOINT ["dotnet", "SicakSoguk.Api.dll"]
