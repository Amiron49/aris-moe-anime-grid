# Anime search

## Goal

Players type part of a title (in any language or synonym) and get a short list of matching anime to pick from. Today `SetCell` needs a raw anime ID.

## Depends on

- Data and ops: stable IDs, cache reload.
- Daily puzzle: the shared clock (`IPuzzleClock`) to know which day's grid applies. Until that exists, use `DateTime.UtcNow`.

## Current state

- `IAnimeSearch` is defined in Core with `Find(string input, int max = 10)` and `PossibleMatches(IAnimeRestriction, params IAnimeRestriction[])`, but nothing implements it.
- `AnimeInfo` has `Title`, `Synonyms`, `Year`, `ImageUrl`, which is enough to render a result row.
- All anime are already in memory (`OfflineAnimeRepository` cache).

## Decisions

- **Result content:** almost nothing. Only title, cover art and year.
- **Date exception:** if the grid has a date-related restriction (today `ReleaseDecade`, later season or year ranges), the year is left out of the results too.
- **Search pool:** the whole database. Search doesn't filter by today's grid and lets the player make mistakes.
- **Near-duplicates:** sequels, recap movies and specials are listed as separate entries. The date exception still applies, so they may show with title and cover only.

## Design

### Search index

Built when the anime cache loads, and rebuilt on reload.

- For each anime, store normalized forms of the title and every synonym.
- Normalization: lowercase, Unicode NFKD with diacritics removed, full-width to half-width, punctuation and repeated whitespace collapsed to one space, and romanization variants folded (`ou`/`ō`/`oo`, `uu`/`ū`).
- Matching tiers, best first:
  1. Exact match on the title or a synonym.
  2. Prefix match.
  3. Word-prefix match (every query word is a prefix of some word in the name).
  4. Substring match.
  5. Fuzzy match (Damerau-Levenshtein, max distance 1 for queries of 4 to 7 chars, 2 for 8+). Skipped for queries under 4 chars.
- Within a tier, rank by AniList popularity rank when the anime is in the top 500, then by the score-based proxy (better-known first), then by title length, then by ID. No AniList calls during search.
- Each anime appears at most once, under the best match of its title or synonyms.
- Minimum query length: 2 characters.

### `PossibleMatches`

`anime.Count(a => all restrictions match a)`. Cached per (grid definition, cell) since grids don't change after creation. Used by the daily puzzle and scoring.

### Date-related flag

Add `bool IsDateRelated { get; }` to `IAnimeRestrictionDefinition`, default `false`. `ReleaseDecade.Definition` returns `true`. A grid is date-related if any of its column or row restrictions are.

### API

```
GET /anime/search?q={text}&max={1..20, default 10}&date={yyyy-MM-dd, optional}
```

Response:

```json
[
  { "id": 5114, "title": "Fullmetal Alchemist: Brotherhood", "coverUrl": "https://...", "year": 2009 }
]
```

- `year` is `null` when the grid for `date` (default today) is date-related.
- No studio, tags, format, score, or synonyms in the response.
- `q` shorter than 2 characters returns an empty list, not an error.

## Tasks

1. **Normalizer.** `TitleNormalizer.Normalize(string)` in Core with unit tests (case, diacritics, full-width, punctuation, romanization).
2. **Index.** `InMemoryAnimeSearch : IAnimeSearch` builds the index from `IAnimeRepository.GetAll()` and rebuilds on reload.
3. **`Find`.** The matching tiers and ranking above. Tests: title, synonym (English and Japanese), typo, short query, no duplicates.
4. **`PossibleMatches`.** With cache. Tests against a small fixture.
5. **Date flag.** Add `IsDateRelated` to definitions. Set it on `ReleaseDecade`. Add `GridDefinition.IsDateRelated`.
6. **Endpoint.** `AnimeController.Search` with the `AnimeSearchResultDto` (`Id`, `Title`, `CoverUrl`, `Year?`). Register `IAnimeSearch` as a singleton.
7. **Tests.** `year` is null exactly when the day's grid is date-related. `max` is clamped.
8. **Performance check.** A benchmark over the full database (about 40k entries). Target under 50 ms per query. If it's slower, add a trigram prefilter.

## Done when

- Typing "frieren", "Sousou no", or "fullmetal brotherhod" returns the expected anime near the top.
- Results show only title, cover, and year, and no year on days with a date-related restriction.
- `PossibleMatches` is available to the daily puzzle and scoring code.
