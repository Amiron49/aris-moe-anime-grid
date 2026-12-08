# Litestream backs up the SQLite database continuously (see docs/deploy.md). Pinned; only its binary is used.
FROM litestream/litestream:0.5.19 AS litestream

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS base
WORKDIR /app
# The Discord result images are drawn with Skia, which finds fonts through fontconfig. Noto CJK covers Japanese titles.
RUN apt-get update     && apt-get install -y --no-install-recommends libfontconfig1 fonts-noto-core fonts-noto-cjk     && rm -rf /var/lib/apt/lists/*
# The SQLite database, the anime-offline-database, the short-lived AniList cache and cached cover images live here.
# Mount a volume to keep them across restarts.
RUN mkdir -p /app/data && chown $APP_UID /app/data
VOLUME /app/data
USER $APP_UID
EXPOSE 8080

FROM node:24-alpine AS web
WORKDIR /web
RUN corepack enable
COPY ["Aris.Moe.Anime.Grid.Web/package.json", "Aris.Moe.Anime.Grid.Web/pnpm-lock.yaml", "Aris.Moe.Anime.Grid.Web/pnpm-workspace.yaml", "./"]
RUN pnpm install --frozen-lockfile
COPY Aris.Moe.Anime.Grid.Web/ ./
RUN pnpm build

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
ARG BUILD_CONFIGURATION=Release
WORKDIR /src
# Restore first with only the project files, so the restore layer is cached until a project file changes.
COPY ["global.json", "Aris.Moe.Anime.Grid.slnx", "./"]
COPY ["Aris.Moe.Anime.Grid/Aris.Moe.Anime.Grid.csproj", "Aris.Moe.Anime.Grid/"]
COPY ["Aris.Moe.Anime.Grid.Core/Aris.Moe.Anime.Grid.Core.csproj", "Aris.Moe.Anime.Grid.Core/"]
COPY ["Aris.Moe.Anime.Grid.DataAccess/Aris.Moe.Anime.Grid.DataAccess.csproj", "Aris.Moe.Anime.Grid.DataAccess/"]
COPY ["Aris.Moe.Anime.Grid.DataAccess.AniList/Aris.Moe.Anime.Grid.DataAccess.AniList.csproj", "Aris.Moe.Anime.Grid.DataAccess.AniList/"]
COPY ["Aris.Moe.Anime.Grid.DataAccess.OfflineAnimeDb/Aris.Moe.Anime.Grid.DataAccess.OfflineAnimeDb.csproj", "Aris.Moe.Anime.Grid.DataAccess.OfflineAnimeDb/"]
COPY ["Aris.Moe.Anime.Grid.DataAccess.Sqlite/Aris.Moe.Anime.Grid.DataAccess.Sqlite.csproj", "Aris.Moe.Anime.Grid.DataAccess.Sqlite/"]
COPY ["Aris.Moe.Anime.Grid.Rendering/Aris.Moe.Anime.Grid.Rendering.csproj", "Aris.Moe.Anime.Grid.Rendering/"]
RUN dotnet restore "Aris.Moe.Anime.Grid/Aris.Moe.Anime.Grid.csproj"
COPY . .
WORKDIR "/src/Aris.Moe.Anime.Grid"
RUN dotnet build "./Aris.Moe.Anime.Grid.csproj" -c $BUILD_CONFIGURATION -o /app/build --no-restore /p:OpenApiGenerateDocuments=false

FROM build AS publish
ARG BUILD_CONFIGURATION=Release
# The release version (2026.12.08.1), set by the deploy workflow; shown in the footer and the admin overview.
ARG APP_VERSION=dev
RUN dotnet publish "./Aris.Moe.Anime.Grid.csproj" -c $BUILD_CONFIGURATION -o /app/publish /p:UseAppHost=false --no-restore /p:OpenApiGenerateDocuments=false     /p:InformationalVersion=$APP_VERSION /p:IncludeSourceRevisionInInformationalVersion=false

FROM base AS final
WORKDIR /app
COPY --from=publish /app/publish .
COPY --from=web /web/dist/Aris.Moe.Anime.Grid.Web/browser ./wwwroot
COPY --from=litestream /usr/local/bin/litestream /usr/local/bin/litestream
COPY --chmod=755 Aris.Moe.Anime.Grid/docker-entrypoint.sh /usr/local/bin/docker-entrypoint.sh
ENTRYPOINT ["/usr/local/bin/docker-entrypoint.sh"]
