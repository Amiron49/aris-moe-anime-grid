# Database migrations

Production uses one SQLite file (`data/anime-grid.db`, see [deploy.md](deploy.md)) and applies migrations on startup
(`Database.Migrate()` in `Program.cs`). Development and tests use SQLite in memory with `EnsureCreated()`, so no
migrations are needed there.

Migrations live in `Aris.Moe.Anime.Grid.DataAccess.Sqlite/Migrations`. They are generated from the
`SqliteGridDbContext` through `SqliteGridDbContextFactory`, so no database file is needed to add one.

## Add a migration

```powershell
dotnet ef migrations add <Name> --project Aris.Moe.Anime.Grid.DataAccess.Sqlite --startup-project Aris.Moe.Anime.Grid --context SqliteGridDbContext
```

Every change to the EF model (`GridDbContext`, `Aris.Moe.Anime.Grid.DataAccess/Models`) needs its own migration.
SQLite can't alter most column definitions in place; EF then rebuilds the table inside the migration. Check the
generated code for `RebuildTable`-style steps on big tables before deploying.

## Remove the last migration (not yet applied anywhere)

```powershell
dotnet ef migrations remove --project Aris.Moe.Anime.Grid.DataAccess.Sqlite --startup-project Aris.Moe.Anime.Grid --context SqliteGridDbContext
```

## Apply migrations to a local file

```powershell
dotnet ef database update --project Aris.Moe.Anime.Grid.DataAccess.Sqlite --startup-project Aris.Moe.Anime.Grid --context SqliteGridDbContext --connection "Data Source=data/anime-grid.db"
```

## Generate an SQL script (for review before a deploy)

```powershell
dotnet ef migrations script --idempotent --project Aris.Moe.Anime.Grid.DataAccess.Sqlite --startup-project Aris.Moe.Anime.Grid --context SqliteGridDbContext -o migrations.sql
```

## Run the app against a file locally

```powershell
$env:Database__UseSqliteInMemory = "false"; dotnet run --project Aris.Moe.Anime.Grid
```
