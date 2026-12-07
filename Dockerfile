FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY global.json Directory.Build.props Directory.Packages.props ./
COPY src/WarehouseShop.Domain/WarehouseShop.Domain.csproj src/WarehouseShop.Domain/
COPY src/WarehouseShop.Application/WarehouseShop.Application.csproj src/WarehouseShop.Application/
COPY src/WarehouseShop.Infrastructure/WarehouseShop.Infrastructure.csproj src/WarehouseShop.Infrastructure/
COPY src/WarehouseShop.Api/WarehouseShop.Api.csproj src/WarehouseShop.Api/

RUN dotnet restore src/WarehouseShop.Api/WarehouseShop.Api.csproj

COPY src/ src/
RUN dotnet publish src/WarehouseShop.Api/WarehouseShop.Api.csproj -c Release --no-restore -o /app/publish

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
WORKDIR /app

COPY --from=build /app/publish .

ENV ASPNETCORE_HTTP_PORTS=8080
EXPOSE 8080

USER $APP_UID
ENTRYPOINT ["dotnet", "WarehouseShop.Api.dll"]
