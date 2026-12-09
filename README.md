<p align="center">
  <img src="docs/brand/anime-grid-1024.png" alt="Anime Grid logo: a 3 by 3 grid of coloured squares" width="160">
</p>

# Anime Grid

[![Deploy](https://github.com/Amiron49/aris-moe-anime-grid/actions/workflows/deploy.yml/badge.svg?branch=dev)](https://github.com/Amiron49/aris-moe-anime-grid/actions/workflows/deploy.yml)
[![Docker image](https://img.shields.io/badge/ghcr.io-amiron49%2Faris--moe--anime--grid-2496ED?logo=docker&logoColor=white)](https://github.com/Amiron49/aris-moe-anime-grid/pkgs/container/aris-moe-anime-grid)
[![Image tag](https://img.shields.io/badge/tag-YYYY.MM.DD.N%20%7C%20latest-2496ED?logo=docker&logoColor=white)](https://github.com/Amiron49/aris-moe-anime-grid/pkgs/container/aris-moe-anime-grid)
[![.NET 10](https://img.shields.io/badge/.NET-10-512BD4?logo=dotnet&logoColor=white)](https://dotnet.microsoft.com)
[![Angular](https://img.shields.io/badge/Angular-22-DD0031?logo=angular&logoColor=white)](https://angular.dev)
[![License: MIT](https://img.shields.io/badge/license-MIT-green)](LICENSE)

A daily anime puzzle: a 3×3 grid where every row and column is a rule ("Studio: Madhouse", "Aired in the 2000s",
"Based on a manga", "Tag: Time Travel"...), and you name one anime for each cell that fits both. Rarer answers score
better. One grid a day, the same for everyone.

**Play it at [anime-grid.aris.moe](https://anime-grid.aris.moe).**

> This site is inspired by [animegrids.app](https://animegrids.app/) and I really like the idea of it, but I couldn't
> stand having to play with the MyAnimeList-based data for a second longer. MAL tags suck and are limited to 3 tags
> ONLY. Sometimes it wastes those tags on stupid shit like "Award winning" instead of having a romance tag, for
> instance. Madness.
>
> So here we are. Hopefully this is better, and since it's open source you can pester me to change stuff around.
>
> (the human behind aris.moe)

## A word about who wrote this

Nobody, really. Every line here (the code, the tests, the migrations, this README and its jokes) was written by
Claude, an AI made by Anthropic. The human behind aris.moe typed requests like "implement the discord bot" and
"push it", and occasionally said no. The site's [About page](https://anime-grid.aris.moe/about) has the full
confession. Read the code with that in mind; it's been tested, not hand-polished.

## Features

- **Daily grid** with rules from studios, producers, tags, formats, release decades, episode counts, source
  material, scores and popularity. Past puzzles stay playable in the archive.
- **Rarity scoring**: picking the obvious answer works, picking the one nobody else thought of works better.
- **No sign-up needed.** You play as an anonymous player identified by a cookie. Make an account later (passkey,
  AniList or MyAnimeList login) to keep your stats across devices and show up on the leaderboard. Accounts can be
  exported and deleted from the account page.
- **Stats, streaks and a weekly leaderboard.**
- **Discord bot**: daily announcements, and players can auto-post their (spoiler-blurred) result picture with
  `/animegrid-autopost`. Server managers choose the channel and whether results are allowed.
- **Admin area**: puzzle management, players, and a live server dashboard (CPU, memory, I/O over server-sent events).
- **Small footprint**: one container with SQLite, replicated to object storage by Litestream. Sized for a small VPS.

Anime data comes from [anime-offline-database](https://github.com/cedya77/anime-offline-database) (ODbL), continued by
cedya77 from [manami-project's original](https://github.com/manami-project/anime-offline-database),
with popularity from AniList. Cover images load straight from MyAnimeList's and AniList's CDNs.

## Stack

| Part | What |
| --- | --- |
| Backend | ASP.NET Core on .NET 10, EF Core with SQLite, ASP.NET Identity (passkeys, OAuth), built-in rate limiting |
| Frontend | Angular 22 (standalone, signals), API client generated with Kiota from the backend's OpenAPI document |
| Images | SkiaSharp, for the Discord result pictures |
| Storage | One SQLite file, streamed to Cloudflare R2 (EU) by Litestream |
| Hosting | Docker behind Caddy (automatic HTTPS), deployed by GitHub Actions on every push to `dev` |
| Tests | TUnit for .NET, Vitest through `ng test` for Angular |

## Repository layout

```
Aris.Moe.Anime.Grid/                    ASP.NET Core host: controllers, auth, Discord, metrics, Dockerfile
Aris.Moe.Anime.Grid.Core/               Game rules: grids, restrictions, scoring, search, daily puzzles
Aris.Moe.Anime.Grid.DataAccess*/        EF Core model, SQLite migrations, AniList and offline anime database
Aris.Moe.Anime.Grid.Rendering/          Result pictures for Discord
Aris.Moe.Anime.Grid.Web/                Angular frontend
Aris.Moe.Anime.Grid*.Tests/             Tests
deploy/                                 Production compose file, Caddyfile and .env template
docs/                                   Deployment, configuration, migrations and the original plans
```

## Running it locally

You need the .NET 10 SDK, Node.js 24 and pnpm (`corepack enable`).

```sh
# Backend on http://localhost:5030, with an in-memory database that starts empty on every run.
cd Aris.Moe.Anime.Grid
dotnet run

# Frontend on http://localhost:4200, proxying API calls to the backend.
cd Aris.Moe.Anime.Grid.Web
pnpm install
pnpm start
```

The first start downloads the anime database, which takes a moment. In development the admin key is `dev-admin-key`:
sign in, open `/admin` and enter it.

Or run the whole thing as a container on port 8080 with the `compose.yaml` in the repository root:
`docker compose up --build`.

### Tests

```sh
dotnet test                                     # backend
cd Aris.Moe.Anime.Grid.Web && pnpm test         # frontend
```

### After changing the API

Building the backend rewrites `Aris.Moe.Anime.Grid.Web/openapi.json`. Regenerate the TypeScript client with
`pnpm generate:api` in `Aris.Moe.Anime.Grid.Web`. Database changes need a migration; see
[docs/migrations.md](docs/migrations.md).

## Deployment

Every push to `dev` runs the tests, builds the image, pushes it to
`ghcr.io/amiron49/aris-moe-anime-grid` and rolls it out to the server over SSH.

- [docs/deploy.md](docs/deploy.md): server setup, GitHub secrets, Caddy, Litestream, memory notes.
- [docs/env-setup.md](docs/env-setup.md): where every value in `.env` comes from, step by step.

## License

[MIT](LICENSE). The anime data belongs to its respective sources and is not covered by this license.
