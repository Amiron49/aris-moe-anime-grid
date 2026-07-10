FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS base
USER $APP_UID
WORKDIR /app
EXPOSE 8080
EXPOSE 8081

FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
ARG BUILD_CONFIGURATION=Release
WORKDIR /src
COPY ["Aris.Moe.Anime.Grid/Aris.Moe.Anime.Grid.csproj", "Aris.Moe.Anime.Grid/"]
RUN dotnet restore "Aris.Moe.Anime.Grid/Aris.Moe.Anime.Grid.csproj"
COPY . .
WORKDIR "/src/Aris.Moe.Anime.Grid"
RUN dotnet build "./Aris.Moe.Anime.Grid.csproj" -c $BUILD_CONFIGURATION -o /app/build

FROM build AS publish
ARG BUILD_CONFIGURATION=Release
RUN dotnet publish "./Aris.Moe.Anime.Grid.csproj" -c $BUILD_CONFIGURATION -o /app/publish /p:UseAppHost=false

FROM base AS final
WORKDIR /app
COPY --from=publish /app/publish .
ENTRYPOINT ["dotnet", "Aris.Moe.Anime.Grid.dll"]
