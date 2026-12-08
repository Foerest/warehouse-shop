# Build context: repository root.
# docker build -f src/WarehouseShop.Bff/Dockerfile -t warehouse-shop-bff .

# 1. Angular app
FROM node:22 AS web
WORKDIR /web
COPY src/WarehouseShop.Web/package.json src/WarehouseShop.Web/package-lock.json ./
RUN npm ci --no-audit --no-fund
COPY src/WarehouseShop.Web/ ./
RUN npx ng build --configuration production

# 2. BFF
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY global.json Directory.Build.props Directory.Packages.props ./
COPY src/WarehouseShop.Bff/WarehouseShop.Bff.csproj src/WarehouseShop.Bff/
RUN dotnet restore src/WarehouseShop.Bff/WarehouseShop.Bff.csproj
COPY src/WarehouseShop.Bff/ src/WarehouseShop.Bff/
RUN dotnet publish src/WarehouseShop.Bff/WarehouseShop.Bff.csproj -c Release --no-restore -o /app/publish

# 3. Runtime: the BFF serves the built Angular app from wwwroot (same origin as /api and /bff).
FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
WORKDIR /app
COPY --from=build /app/publish .
COPY --from=web /web/dist/warehouse-shop-web/browser ./wwwroot

ENV ASPNETCORE_HTTP_PORTS=5080
EXPOSE 5080

USER $APP_UID
ENTRYPOINT ["dotnet", "WarehouseShop.Bff.dll"]
