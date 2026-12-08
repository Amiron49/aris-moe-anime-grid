# Database migrations

Production uses Postgres and applies migrations on startup (`Database.Migrate()` in `Program.cs`).
Development uses SQLite in memory with `EnsureCreated()`, so no migrations are needed there.

Migrations live in `Aris.Moe.Anime.Grid.DataAccess.Postgresql/Migrations`. They are generated from the
`PostgresGridDbContext` through `PostgresGridDbContextFactory`, so no running database is needed to add one.

## Add a migration

```powershell
dotnet ef migrations add <Name> --project Aris.Moe.Anime.Grid.DataAccess.Postgresql --startup-project Aris.Moe.Anime.Grid --context PostgresGridDbContext
```

Every change to the EF model (`GridDbContext`, `Aris.Moe.Anime.Grid.DataAccess/Models`) needs its own migration.

## Remove the last migration (not yet applied anywhere)

```powershell
dotnet ef migrations remove --project Aris.Moe.Anime.Grid.DataAccess.Postgresql --startup-project Aris.Moe.Anime.Grid --context PostgresGridDbContext
```

## Apply migrations manually

```powershell
dotnet ef database update --project Aris.Moe.Anime.Grid.DataAccess.Postgresql --startup-project Aris.Moe.Anime.Grid --context PostgresGridDbContext --connection "Host=localhost;Database=anime_grid;Username=postgres;Password=postgres"
```

## Generate an SQL script (for review before a deploy)

```powershell
dotnet ef migrations script --idempotent --project Aris.Moe.Anime.Grid.DataAccess.Postgresql --startup-project Aris.Moe.Anime.Grid --context PostgresGridDbContext -o migrations.sql
```
