# Frontend

## Goal

A fast, mobile-friendly web page where a player sees today's grid, taps a cell, searches for an anime, and sees their result.

## Depends on

- Anime search: `GET /anime/search`.
- Gameplay and scoring: `GridStateDto`, `SetCell`, `GiveUp`, `Reveal`.
- Daily puzzle: `IPuzzleClock.NextRollover` for the countdown.
- Data and ops: the Docker build stage for the frontend.

The UI can be built in parallel against mocked responses using the DTO shapes in the gameplay and search plans.

## Current state

Nothing yet. OpenAPI is only mapped in development (`app.MapOpenApi()`), and there's no static file hosting.

## Decisions

- **Stack:** Angular, with pnpm as the package manager (no npm or yarn lockfiles).
- **API client:** generated with Kiota (TypeScript) from the backend's OpenAPI document. No hand-written HTTP calls.
- **Hosting:** served by ASP.NET from the same origin as the API.
- **Look:** unstyled MVP. Functional and user friendly, plain black and white, nothing fancy.
- **Spoilers:** no special handling for cover images in the reveal.

## Design

### Project layout

```
Aris.Moe.Anime.Grid.Web/          Angular app (standalone components, signals)
  src/app/api/                    Kiota output (generated, committed)
  src/app/core/                   ApiService (wraps Kiota), clock/countdown
  src/app/grid/                   GridComponent, CellComponent
  src/app/picker/                 AnimePickerComponent
  src/app/result/                 ResultComponent
  package.json                    "packageManager": "pnpm@<version>"
```

One route (`/`) for the MVP. Room for `/stats` and `/privacy` later (players plan).

### Screens

**Grid**
- Header: date, guess counter, countdown to the next grid.
- (N+1)x(N+1) table: top-left empty, column labels across the top, row labels down the side, cells in between. Labels have a small "?" that shows the description.
- Cell states: empty (tappable), filled (cover, title, tier label), placeholder (anime no longer exists), wrong-guess flash (brief border + error message).
- "Give up" button with a confirm.

**Picker** (opens when tapping an empty cell)
- Shows the cell's column and row labels.
- Search box, 250 ms debounce, minimum 2 chars, up to 10 results.
- Each result: cover thumbnail, title, year (hidden when the API sends none).
- Keyboard: arrows to move, Enter to pick, Esc to close.
- On a wrong guess: keep the picker open, show the error, clear the selection.

**Result** (when finished)
- Total score, guess count, per-cell tiers.
- Reveal: per cell, number of possible answers and the examples.
- Share button (sharing plan).

### Style

Black text on white, system font, 1px black borders, no colors except the tier emoji. Minimum touch target 44px. Grid fits a 360px wide phone without scrolling.

### API client (Kiota)

- Add `microsoft.openapi.kiota` to `dotnet-tools.json` (alongside the StrawberryShake tool already listed there).
- Emit `openapi.json` at build time with `Microsoft.Extensions.ApiDescription.Server` (`OpenApiGenerateDocuments`), into `Aris.Moe.Anime.Grid.Web/openapi.json`.
- `pnpm generate:api` runs `dotnet kiota generate -l typescript -d openapi.json -c AnimeGridClient -o src/app/api --clean-output`.
- `ApiService` creates the client with `FetchRequestAdapter` and an anonymous auth provider. Requests are same-origin, so the cookie is sent automatically.
- CI check (later): regenerate and fail if `src/app/api` changed.

### Hosting

- Dev: `ng serve` with `proxy.conf.json` forwarding `/anime`, `/DailyAnimeGrid`, `/GridDefinition`, `/admin` to the .NET app. Or run the API with the SPA proxy.
- Prod: `ng build` output copied to `wwwroot`. `app.UseStaticFiles()` and `app.MapFallbackToFile("index.html")`.

## Tasks

1. **Scaffold.** `pnpm dlx @angular/cli new Aris.Moe.Anime.Grid.Web --package-manager pnpm --routing --style css --ssr false`. Commit `pnpm-lock.yaml`. Set `packageManager`.
2. **OpenAPI at build.** Add `Microsoft.Extensions.ApiDescription.Server` to the web project and write `openapi.json` to the Angular project.
3. **Kiota.** Add the tool, the `generate:api` script, the generated client, and `ApiService`.
4. **Grid and cells.** Render `GridStateDto`, cell states, guess counter, countdown.
5. **Picker.** Search, keyboard support, wrong-guess handling.
6. **Give up and result.** Result screen with score and reveal.
7. **ASP.NET hosting.** Static files and fallback in `Program.cs`, dev proxy config.
8. **Docker.** Node stage: `corepack enable`, `pnpm install --frozen-lockfile`, `pnpm build`, copy `dist/.../browser` into `wwwroot`.
9. **Tests.** Component tests for cell states and the picker (Angular's default test runner). One end-to-end happy path later (Playwright).

## Done when

- On a phone, a player can open the site, fill today's grid by searching, give up or finish, and see the score and reveal.
- `pnpm generate:api` regenerates the client from the backend with no manual edits.
- The Docker image serves both the API and the Angular app.
