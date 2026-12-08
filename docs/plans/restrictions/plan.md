# Restrictions catalog

## Goal

Grids stay fresh and fair: good restrictions, sensible labels players understand, and no restrictions that are unclear, redundant, or rely on noisy data.

## Depends on

- Data and ops: correct score mapping and `Top` (used by `Score`, `Top`, and the quality filter).
- Feeds into the daily puzzle (candidates and weights) and the frontend (labels and descriptions).

## Current state

- Restrictions: `BasedOn` (original, manga, light novel; matched via tags), `Format`, `ReleaseDecade`, `Score` (minimum), `Studio`, `Tag`, `Top` (rank by score).
- Each has `Matches`, `Explain`, a `Definition` and a `ValueProvider`. Serializers are registered automatically by `AddAnimeRestrictionSerializers`, and stored as `{ "type": ..., "value": ... }` JSON.
- `GridDefinition.BuildCandidates` considers **every** tag and studio in the database, so obscure tags can show up.
- The tags `original work`, `based on a manga` and `based on a light novel` are candidates both as `Tag` and as `BasedOn`, so a grid can contain the same rule twice under different names.
- `Score` and `Top` both come from the same score data, so a grid can pair "Score >= 8.0" with "Top 250", which is nearly the same rule.
- `Explain()` texts are terse (`Tag` just shows the raw tag, `Score` shows `Score >= 8.0`).
- The offline database has data not used yet: episode count, duration, season, producers, status, relations.

## Decisions

- **Tag filtering:** automatic for now, no curated list.
- **Favorite restriction types:** format, original work, tag, decade and top. Those get priority over new types.
- **Popularity:** use AniList's popularity ranking for the top 500 anime, refreshed weekly, within AniList's terms (short-lived caching only, no mirroring or long-term storage). See below.

## Popularity

The offline database's rating is an average score (how good people think it is), not popularity (how many people know it). It has no member or vote counts. So popularity comes from AniList instead.

- **Source:** AniList GraphQL, `Page(perPage: 50) { media(type: ANIME, sort: POPULARITY_DESC) { id idMal popularity } }`, pages 1 to 10. That's the top 500 most popular anime in 10 requests.
- **Refresh:** weekly. The data is held in memory, keyed to our anime IDs (via `idMal`, or the AniList `id` for anime without a MAL ID). Only the rank and the popularity count are kept. Nothing else from AniList is stored.
- **Terms:** AniList's [terms](https://anilist.gitbook.io/anilist-apiv2-docs/docs/guide/terms-of-use) forbid hoarding, mass collection and using the API as a data store. Ten requests a week, held in memory, is well within that. See the data-ops plan for the client and the restart cache.
- **Fallback:** if AniList is unreachable and there's no cached list, `Popular` restrictions aren't generated that day and scoring falls back to the score-based proxy (see the gameplay plan).

## Design

### Candidate quality filter

Config:

```json
"Restrictions": {
  "WellKnownPoolSize": 3000,
  "MinWellKnownMatches": 30,
  "ExcludedTags": ["original work", "based on a manga", "based on a light novel"],
  "TypeWeights": { "Format": 3, "BasedOn": 3, "Tag": 3, "ReleaseDecade": 3, "Top": 3, "Popular": 2, "Studio": 1, "Score": 1 },
  "PopularThresholds": [100, 250, 500]
}
```

- The "well-known pool" is the AniList top 500 by popularity when available, otherwise the top `WellKnownPoolSize` anime by `Top` rank.
- A `Tag` or `Studio` is only a candidate if at least `MinWellKnownMatches` anime in that pool have it. This drops obscure tags and tiny studios automatically.
- `ExcludedTags` are never `Tag` candidates because `BasedOn` covers them.

### Weighted selection

`Generate` currently shuffles candidates uniformly. Instead, order them by a weighted random key (`-ln(random) / weight`), so the preferred types show up more often but others still appear.

### Families (no redundant pairs)

Each restriction definition gets a `Family`:

| Family | Restrictions |
|---|---|
| Rating | `Score`, `Top` |
| Popularity | `Popular` |
| Source | `BasedOn` |
| Time | `ReleaseDecade` (later season, year range) |
| Format | `Format` |
| Studio | `Studio` |
| Tag | `Tag` |

A grid may contain at most one restriction from the Rating family, and at most one from Popularity, Source, Format and Time each. Tag and Studio can repeat (capped by `MaxTagsPerGrid` in the daily puzzle plan).

### Labels

`Explain()` becomes a short label, and a new `Describe()` gives one sentence for the "?" tooltip.

| Restriction | Label | Description |
|---|---|---|
| Format | `TV series` / `Movie` / `OVA` / `ONA` / `Special` | "Released as a movie." |
| BasedOn | `Original work` / `Based on a manga` / `Based on a light novel` | "Adapted from a manga." |
| Tag | `Tag: Isekai` (title case) | "Tagged 'isekai' on anime databases." |
| ReleaseDecade | `Released in the 2010s` | "First aired between 2010 and 2019." |
| Top | `Top 100 rated` | "Among the 100 highest-rated anime." |
| Score | `Rated 8.0+` | "Average rating of 8.0 or higher." |
| Studio | `Studio: MAPPA` | "Animated by MAPPA." |
| Popular | `Top 100 most popular` | "Among the 100 most popular anime on AniList." |

### Date-related flag

`ReleaseDecade` sets `IsDateRelated = true` (see the anime search plan). Any future time-based restriction does too.

## Tasks

1. **Exclude duplicate tags.** Skip `ExcludedTags` as `Tag` candidates. Test.
2. **Quality filter.** Apply the well-known pool rule to `Tag` and `Studio` in `BuildCandidates`. Tests with a fixture.
3. **Families.** Add `Family` to `IAnimeRestrictionDefinition`. Enforce the per-family limits in `TrySelect`. Tests.
4. **Weights.** Weighted ordering in `Generate`, configured by `TypeWeights`. A statistical test (over many generations the preferred types dominate).
5. **Labels.** New `Explain()` texts and `Describe()`. Update the tests that assert on `Explain()` output.
6. **Config.** `RestrictionOptions` bound from appsettings and passed into generation.
7. **`Popular` restriction.** `Popular(int n)` matches anime whose AniList popularity rank is at most `n`. Value provider, serializer, family Popularity, label. Only generated when the popularity list is loaded. Tests with a fake `IAnimePopularity`.
8. **Later: new types.** `Season`, `EpisodeCount` range, `Producer`, `HasSequel` (needs relation types), narrower year ranges. Each with a definition, value provider, serializer test and family.

## Done when

- Generated grids never contain two Rating-family rules or the same source rule twice.
- Over 100 generated grids, every tag or studio used is one most players would recognize, and the five preferred types make up most restrictions.
- Every restriction has a readable label and a one-line description.
- "Top 100 most popular" style restrictions appear in grids, and disappear cleanly if AniList is down.
