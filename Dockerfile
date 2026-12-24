FROM mcr.microsoft.com/mssql/server:2022-latest AS setup
COPY infra/setup.sh /setup.sh
ENTRYPOINT ["/bin/bash", "/setup.sh"]

FROM node:24-bookworm-slim AS web
WORKDIR /web
COPY web/package*.json ./
RUN --mount=type=cache,target=/root/.npm npm ci --no-audit --no-fund
COPY web/ ./
RUN npm run build

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS publish
ARG SERVICE=Gateway
WORKDIR /src
COPY backend/ ./backend/
RUN --mount=type=cache,target=/root/.nuget/packages,sharing=locked \
    dotnet publish "backend/$SERVICE/$SERVICE.csproj" -c Release -o /out -p:UseAppHost=false -m:1

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS service
ARG SERVICE=Gateway
ENV SERVICE=$SERVICE ASPNETCORE_URLS=http://+:8080
WORKDIR /app
COPY --from=publish /out/ ./
USER $APP_UID
EXPOSE 8080
ENTRYPOINT ["sh", "-c", "exec dotnet \"$SERVICE.dll\""]

FROM service AS gateway
COPY --from=web /web/dist/ ./wwwroot/
