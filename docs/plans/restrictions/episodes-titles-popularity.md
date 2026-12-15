# New clue types, weights and cell sizes

## Goal

Three more kinds of clues, so grids feel less samey: how long a show is, something about its title, and how popular it is. Every new clue must be fair (a player can tell whether an anime fits) and usable by the generator (it pairs with enough other clues to give a sensible cell).

Alongside that, better control over the grid mix: weights that work per type of clue, and a cell minimum that isn't a hard 50, so small cells full of famous answers (like "Top 100 most popular") become possible.

## Depends on

- The restrictions catalog ([plan.md](plan.md)): families, type weights, labels, `Describe()`, and the quality filter.
- Data and ops: the anime-offline-database loader (`OfflineAnimeLineParser`) and the AniList top 500 (`IAnimePopularity`, `AniListPopularityStore`).
- Gameplay and scoring: rarity scoring through `AnimeRarity`.

## Current state

Two of the three already exist in a first version:

- **`EpisodeCount`** ships with four buckets: `OneCour` (9 to 14), `TwoCour` (15 to 28), `Long` (29 to 99) and `VeryLong` (100+). Family `Length`, weight 1. Unknown episodes (stored as 0) and single episodes match no bucket. Ongoing shows count with whatever number the database has today.
- **`Popular`** matches the AniList top N (100, 250, 500), cumulative. Family `Popularity`, weight 2. Only generated while the list is loaded. Matching reads `AnimeInfo.PopularityRank`, which is null both for "outside the top 500" and for "no list loaded".
- **Title clues** don't exist.

How grading works today, because it matters for stability:

- A guess is checked with `Matches()` against the **current** anime data and the **current** popularity list. Nothing is frozen per grid except the restriction's config (stored as `{ "type", "value" }`, enums by name).
- A correct cell is locked with the cell score it got at that moment, so locked cells never change. What can drift is which *remaining* answers are accepted, and the "N possible anime" count (recomputed hourly).
- Archive plays exist and count toward stats and streaks, so a grid can be played months after it was made.
- The search picker shows each anime's **main title** (`AnimeInfo.Title`), cover and year. Search matches the main title and all synonyms, by prefix and by substring.

Data the loader reads but doesn't keep: `status` (FINISHED, ONGOING, UPCOMING, UNKNOWN) and `duration`.

### How the numbers below were measured

Measured on 2026-12-09 with the offline database file in `W:/tmp` (32,390 anime with a MAL or AniList ID) and the AniList top 500 fetched on 2026-12-08 (all 500 matched an anime in the database). Rules were emulated in a Python script against the same candidates the generator builds (332 viable ones: tags and studios that pass the well-known filter, formats, source, decades, score and rank thresholds, `Popular`).

Columns in the tables:

- **All:** anime that match, out of 32,390.
- **Top 500:** of those, how many are in the AniList top 500. A rough "can a normal player think of one" number.
- **Partners:** how many of the 332 existing candidates give a cell between 50 and 1000 anime when paired with it. Below about 20 the generator will rarely place it; above 150 it fits almost anywhere.

## Decisions

Answered by you on 2026-12-09, plus my calls where noted.

- **Title clues judge the main title only**, the one shown in the search picker and on the grid. Synonyms don't count. The top 500 have a median of 22 synonyms each, in many languages, so "any title" makes nearly every rule true (481 of the top 500 have *some* one-word title).
- **First title clues:** one-word title, contains a number, honorific, starting letter.
- **Title clues may be partly searchable.** Typing "-kun" finds candidates, but the player still has to pick one that fits the other clue, and the search doesn't show everything.
- **Episode count:** "One cour" stays 9 to 14. "Long-runner (50+)" replaces 29 to 99.
- **Popularity:** add "Outside the top 500". No bands inside the top 500.
- **No grace margin and no frozen answer sets.** Grids are graded on this week's data, popularity included. Old grids drift a little, as they already do. (Freezing the top 500 per grid would also build a history of AniList's rankings, which their terms forbid.)
- **Weights are per type**, so a type's chance doesn't depend on how many candidates it has.
- **The cell minimum is fuzzy**, around 50, rarely down to 30.
- **Obvious clues carry a hand-set booster** that lowers the minimum of their cells, down to 5 for "Top 100 most popular". Not a formula.
- *My call:* old meanings are never changed in place. Configs are stored by enum name and old grids are graded live, so changing what `OneCour` means would change every old grid that used it. New meanings get new members. Retired ones stay loadable (as `Season` did).
- *My call:* shows still airing don't count for bounded episode ranges, since their count changes with every update.
- *My call:* one title clue per grid (new limited family `Title`).
- **Rating and popularity are one family.** `Score`, `Top`, `Popular` and `Unpopular` all answer "how highly regarded / well known is it", so a grid gets at most one of them, with one exception: a rating clue (`Score` or `Top`) may appear together with `Unpopular`. That pair pulls in opposite directions ("great, but few watched it") and makes a hidden-gem cell, for example "Top 100 rated × Outside the top 500" with 70 answers. `Unpopular` is `NoBoost`, so these cells keep the normal minimum. Today `Rating` and `Popularity` are separate families, which allows "Top 10 rated × Top 250 most popular" (doubling down) and "Top 50 rated × Outside the top 500" (confusing: rated means average score, popular means how many people have it on their list; the overlap is niche sequels and donghua with small, devoted audiences).
- Booster values stay as proposed for now; "Rated 8.5+" stays at 0.5.

## Design

### Episode count

#### What the data looks like

- Unknown episodes (0): 512 anime, almost all `UPCOMING` (400) or `ONGOING` (105). None in the top 500.
- Ongoing: 367 anime, 5 in the top 500 (One Piece at 1168, the current Re:Zero and Slime seasons, and two others).
- Single episode: 16,132 anime, mostly movies and specials. In the top 500 it's 45 movies, one special and one ONA.
- 123 movies have more than one episode (compilations, anthology films).
- Episode counts are **per entry**, and seasons are separate entries. "Attack on Titan Season 3 Part 2" has 10, not the franchise total. Players will think in franchises unless the description says otherwise.
- Top 500 by count: 12 episodes (176), 13 (77), 24 (48), 25 (32), 11 (25), 26 (17). Above 28 episodes there are only 34 anime in the top 500.

#### Bucket options

| Rule | All | Top 500 | Partners | Notes |
|---|---:|---:|---:|---|
| 1 episode | 16,132 | 47 | 220 | Mostly repeats `Format: Movie`. Not a bucket (already decided). |
| 2 to 8 | 4,482 | 11 | 162 | Mostly OVAs. Nobody remembers these. |
| **9 to 14 (`OneCour`, today)** | 4,806 | 292 | 298 | |
| 10 to 13 | 4,596 | 289 | 298 | Practically the same as 9 to 14. |
| ≤ 13, any format | 25,327 | 347 | 264 | Swallows every movie and special. |
| ≤ 13, TV and ONA only | 7,029 | 295 | 293 | Adds ONA shorts and short TV. |
| **15 to 28 (`TwoCour`, today)** | 3,065 | 122 | 226 | |
| 29 to 99 (`Long`, today) | 2,773 | 11 | 88 | Hard to remember, odd boundaries. |
| **50+ (new)** | 2,375 | 23 | 74 | The person's "Long-runner". Includes 100+. |
| **100+ (`VeryLong`, today)** | 620 | 17 | 24 | Rarely placeable alone. |
| 200+ | 205 | 8 | 6 | Too small. |

The person's "One cour (≤13 eps)" can't be taken literally: with movies and specials included it matches 25,327 anime. Among shows people know, "9 to 14" and "≤ 13 TV episodes" give the same answers (292 vs 295 in the top 500), so the existing bucket stays and gets a label that says "one cour".

#### Proposal

- **Generate:** `OneCour` (9 to 14), `TwoCour` (15 to 28), new `FiftyPlus` (50+), `VeryLong` (100+). Same family, so at most one per grid.
- **Stop generating** `Long` (29 to 99). Keep it loadable.
- **Labels:** `One cour (9–14 episodes)`, `Two cours (15–28 episodes)`, `Long-runner (50+ episodes)`, `100+ episodes`. Descriptions add "Counts this entry only: each season is listed separately." The labels for the existing members change, their meaning doesn't.
- **Status:** keep `status` on `AnimeInfo` (new `AiringStatus` enum). `OneCour` and `TwoCour` only match `FINISHED` anime. `FiftyPlus` and `VeryLong` also match ongoing shows that already have that many, since an airing count only goes up. 0 never matches anything.
- **Not `IsDateRelated`.** The picker shows no episode counts, so nothing gives the answer away.
- **Later idea, not measured:** "Short episodes (under 15 minutes)" from `duration`, in the same `Length` family. The `short episodes` tag is already excluded as a meta tag, so this would be the clean way to bring it back.

### Title trivia

#### Which title counts

The main title in the database is mostly the romaji title ("Shingeki no Kyojin"), sometimes English ("One Punch Man", "Black Clover"). Many players know shows by their English names, so a title clue will sometimes surprise them. That's acceptable because the picker shows the main title before they commit: the clue is fully checkable, it just isn't checkable from memory. Every description says "Judged on the title shown in the search results."

How much the choice matters, top 500 only:

| Rule | Main title | Any title (main or synonym) |
|---|---:|---:|
| One word | 67 | 481 |
| Contains a digit | 91 | 242 |
| Has a colon | 105 | 292 |
| Contains "no" as a word | 171 | 189 |
| Honorific (-san, -kun …) | 30 | 36 |

"Any title" is unusable for the structural rules. The word rules ("no", honorifics) barely care, because synonyms are mostly translations.

#### The full brainstorm, measured on the main title

| Rule | All | Top 500 | Partners | Verdict |
|---|---:|---:|---:|---|
| **Contains a number** (digit, or roman numeral II to XIII) | 4,675 | 103 | 221 | **Yes.** "Mob Psycho 100", "Sword Art Online II", "Jujutsu Kaisen 2nd Season", "Hunter x Hunter (2011)". |
| Contains a digit only | 4,278 | 91 | 203 | Fold into the rule above. |
| Roman numeral only | 448 | 15 | 44 | Too small alone. |
| Number words (one, ichi, san …) | 1,918 | 47 | 133 | **No.** "san" is also the honorific, "go", "ni", "man" are ordinary words. Not checkable. |
| **One-word title** | 3,409 | 67 | 178 | **Yes.** "Naruto", "Bleach", "Horimiya", "Toradora!", "Steins;Gate". Words are split on spaces only. |
| Two words | 6,022 | 93 | 256 | Possible, but less fun than one word. |
| **Long title (10+ words)** | 1,249 | 25 | 84 | **Yes**, as "Light-novel-style long title". 8+ words would give a bigger pool; tune after a test run. |
| 6+ words | 7,361 | 124 | 249 | Too broad to feel special. |
| 40+ characters | 4,703 | 86 | 208 | Same idea as word count, harder to count by eye. |
| **Contains "no"** (the particle, as a word) | 6,373 | 171 | 277 | **Yes.** "Shingeki no Kyojin", "Kimetsu no Yaiba", "Koe no Katachi". Fun, very anime, low ambiguity. |
| Contains "wa" | 906 | 33 | 69 | Maybe later. |
| Contains "to" | 1,319 | 22 | 68 | No: clashes with English "to". |
| Contains "the" | 1,198 | 18 | 81 | No: really means "main title is English". |
| **Has `!` or `?`** | 2,897 | 40 | 158 | **Yes.** "Haikyuu!!", "K-On!", "Bocchi the Rock!", "Sakamoto desu ga?". |
| Ends with `!` | 1,194 | 23 | 90 | Fold into the rule above. |
| Contains `?` | 266 | 4 | 15 | Too small alone. |
| **Has a colon** | 8,065 | 105 | 247 | **Maybe.** Simple and checkable, but overlaps with sequels ("Shingeki no Kyojin: The Final Season"). |
| Subtitle (colon, " - " or ~) | 8,107 | 105 | 247 | Same as colon in practice. |
| **Honorific** (-san, -kun, -chan, -sama, -senpai, -sensei, -dono) | 1,221 | 30 | 75 | **Yes.** "Kaguya-sama", "Komi-san", "Hanako-kun", "Nozaki-kun". |
| **Starts with a letter** | K 2,826 / S 3,545 / M 2,514 | K 63 / S 65 / M 31 | K 164 / S 184 / M 146 | **Yes, for common letters only** (see below). |
| Season or sequel marker | 2,885 | 93 | 185 | **No, as a title rule.** Regexes misfire ("Mob Psycho 100" looks like a sequel). Better as a relation-based "Is a sequel" clue later. |
| Colour word (en + romaji) | 591 | 17 | 41 | **No.** Romaji homonyms: "shiro" is white or castle ("Howl no Ugoku Shiro"), "ao", "kin", "gin". Not checkable without Japanese. |
| Animal word | 723 | 17 | 45 | **No**, same homonym problem ("kumo", "uma", "tora"). |
| Food word | 265 | 8 | 17 | **No**: small, and "pan", "momo" are ambiguous. |
| Pronoun (kimi, boku, ore, watashi) | 572 | 31 | 40 | Maybe later. "Kimi no Na wa.", "Boku no Hero Academia". |
| Theme words (sekai, mahou, gakuen, monogatari, isekai) | 198 to 555 | 5 to 26 | 18 to 49 | **No.** Small, and they repeat tags. |
| Symbols (☆ ♪ ♡), `&`, all caps | 149 to 432 | 0 to 4 | 5 to 34 | **No.** Too small. |
| English title differs from romaji | | | | **Not possible.** Synonyms aren't labelled by language, and storing AniList's English titles would be mirroring. |

#### Starting letter

Letters with enough well-known anime: K (63 in the top 500), S (65), B (38), T (39), H (31), M (31), D (28). Rules:

- First letter of the main title after normalization (accents removed, full-width folded). A leading digit or symbol never matches.
- No skipping of "The" or "A": what you see is what counts.
- Only letters with at least `MinWellKnownMatches` (30) top 500 anime are generated, the same filter tags use. Today that's B, H, K, M, S, T.

#### Search makes title clues easier

Search matches substrings of every title, so a player can type "no" or "-kun" and scroll. A title clue is therefore partly a search puzzle, not a memory puzzle. That's fine when it's one axis of the cell, since the other clue still needs knowledge. It's why the plan caps title clues at one per grid and starts with a low weight. Rarity scoring still rewards picking an obscure match over the obvious one.

#### Proposal

- **`TitleTrait`** restriction, family `Title` (limited to one per grid). First version, as chosen:
  - `HasNumber`: a digit, or a standalone roman numeral II to XIII.
  - `OneWord`: no spaces.
  - `Honorific`: a hyphen followed by san, kun, chan, sama, senpai, sempai, sensei or dono, at the end of a word, or senpai, sempai or sensei as a word of its own (added Dec 2026: "Chiisai Senpai no Hanashi" was rejected). Standalone san, kun, chan and sama stay out: 91, 11 and 16 titles on the 2026-50 data, nearly all Chinese words or Japanese numbers ("San no Shou", "Wu Dong Qian Kun", "Jackie Chan").
- **Later, if the first ones play well:** `LongTitle` (10+ words), `HasNo` (the particle "no"), `Exclaims` (`!` or `?`), `HasColon`. They are measured above, so adding one is an enum member, a label and a test.
- **`TitleStartsWith`** restriction, same family, value is one letter.
- Labels and descriptions, for example `Title has a number` / "The title shown in search contains a digit or a roman numeral (II, III …).", `One-word title` / "The title shown in search is a single word, like Naruto or Toradora!.", `Title has an honorific` / "The title has -san, -kun, -chan, -sama, -senpai or -sensei, like Komi-san.", `Title starts with K`.
- Matching runs on `AnimeInfo.Title` as stored, except `TitleStartsWith`, which uses `TitleNormalizer` for the first character. The generator calls `Matches` over all 32k anime per candidate, so the traits are computed once per anime at load time (a small `[Flags]` field), not by regex on every call.
- **Not `IsDateRelated`.** The title is shown no matter what, and that is the point.
- Main titles can change when the offline database switches its source title. That's rare and the same kind of drift tags already have.

### Popularity bands

#### What the data looks like

| Rule | All | Partners | Partners by type |
|---|---:|---:|---|
| Top 100 (`Popular 100`, today) | 100 | 24 | mostly tags, score |
| Rank 101 to 250 | 150 | 42 | mostly tags |
| Rank 251 to 500 | 250 | 67 | mostly tags |
| Rank 101 to 500 | 400 | 134 | mostly tags |
| **Outside the top 500** | 31,890 | 247 | 237 tags, a few rank, score and decade |

- Bands inside the top 500 are small by definition, and a cell needs 50 matches, so a band of 100 can only pair with clues that cover half of it. That's why `Popular 100` already shows up rarely, and why narrow bands (101 to 250) add little.
- "Outside the top 500" pairs well with tags and with rating clues: "Top 100 rated" ∩ outside = 70 anime, "Top 250 rated" ∩ outside = 151. That's a nice "hidden gem" cell. It doesn't pair with formats (TV ∩ outside = 8,471, too many).
- Popularity counts at ranks 1, 100, 250 and 500: 1,087,149 / 384,528 / 232,111 / 142,134. 31 anime are within 5% of the #500 count, 61 within 10%, 14 within 3% of #100. These are the anime that can cross a boundary from week to week. New seasonal hits climb fast too. I couldn't measure real weekly churn, because only one list exists.

#### Proposal

- **New `Unpopular` restriction** (family `Rating`, merged with popularity, see Decisions): "Outside the 500 most popular". Value-less in practice; store the threshold (500) so it can be tuned later without changing old grids.
- **No bands inside the top 500.** Keep `Popular` 100/250/500 as it is. A "101 to 500" band was the only one big enough, and it was turned down.
- **Popularity must be known to match.** Today `PopularityRank == null` means both "outside" and "not loaded". For `Unpopular` that difference matters: with no list, every anime would match. Add `AnimeInfo.PopularityKnown` (set together with `PopularityRank` in `OfflineAnimeRepository`). `Unpopular.Matches` requires it. With no list and no restart cache, cells with a popularity clue accept nothing, same as `Popular` today. The restart cache makes that rare.
- **Graded live, no grace margin.** Popularity cells grade against this week's list, like every other clue grades against this week's anime data. The tooltip says "Based on this week's AniList ranking."

#### How unstable is that, really?

Every clue is already graded live, not just popularity. The anime data updates weekly too, so tags get added or removed, episode counts get fixed, and main titles change now and then. A grid replayed a year later is already a slightly different puzzle. Popularity adds a bit more on top:

- **Week to week:** only anime near a cutoff move. 61 anime sit within 10% of #500's count, 14 within 3% of #100. A few of them cross each week, mostly new seasonal shows climbing in. A cell with 50+ answers loses or gains a handful.
- **Months later:** bigger. New hits push older shows out of the top 500, and a sequel airing pulls its earlier seasons up. "Outside the top 500" can stop accepting an anime that was a valid answer when the grid was made.
- **Locked cells never change.** Only guesses made later are affected, and those players already play on different data.

So you read the scope right: it's the same "loosey goosey" as the rest, a bit stronger for popularity. A grace margin would only smooth the first few weeks, so it's dropped.

#### Interaction with rarity scoring

Obscurity puts the top 500 between 0 and 0.5 (`TopListShare`) by rank, and everything outside between 0.5 and 1. So a popularity clue fixes the score range of its cells:

- `Popular 100` cells can score at most about 10 per cell. Every answer is "Common".
- `Unpopular` cells score at least 50 per cell. Every answer is at least "Uncommon".

That's accepted. A "Top 100" cell is easy because its answers are the most famous shows, so a low score fits. An "Outside the top 500" cell is hard because you must know something obscure, so a high floor fits. What's wrong today is the other side: the 50-answer minimum makes "Top 100" cells rare and, when they do appear, oddly broad. The next section fixes that.

### Weights and cell size

#### Category weights

`TypeWeights` exist already, but each weight applies **per candidate**, not per type. Tags have 301 candidates and every other type has 1 to 7, so tags win almost every early slot and only the cap (`MaxTagsPerGrid`, 3) stops them. Simulating today's weights (without the 50 to 1000 check) gives:

| Type | Clues per grid today | With per-type weights (below) |
|---|---:|---:|
| Tag | 3.0 (always the cap) | 1.6 |
| BasedOn | 0.3 | 0.6 |
| Format | 0.5 | 0.6 |
| ReleaseDecade | 0.6 | 0.6 |
| Top | 0.4 | 0.5 |
| EpisodeCount | 0.1 | 0.4 |
| Popular | 0.2 | 0.4 |
| TitleTrait | | 0.3 |
| Studio | 0.1 | 0.3 |
| TitleStartsWith | | 0.2 |
| Unpopular | | 0.2 |
| Score | 0.2 | 0.2 |
| Producer | 0.4 | 0.1 |

(Out of 6 clues. The real generator then drops pairs that miss 50 to 1000, which shifts these a little. The producer count was estimated.)

Proposal:

- **A weight is per type.** Each candidate gets `TypeWeight / candidates of that type`, so "Tag 6" means the tag type as a whole is twice as likely as "Format 3", whether there are 5 tags or 300.
- **Defaults:** Tag 6, Format 3, BasedOn 3, ReleaseDecade 3, Top 3, EpisodeCount 2, Popular 2, TitleTrait 1.5, Unpopular 1, TitleStartsWith 1, Studio 1, Score 1, Producer 0.5. Your favourites (format, original work, tag, decade, top) stay on top.
- **Category = type.** The families stay as they are for "at most one per grid". If you'd rather tune whole groups (all title clues together), a `FamilyWeights` layer can split a family's weight across its types; I'd only add that if type weights turn out too fiddly.
- The admin "generate" screen should show the type mix of the last 100 generated grids, so weights can be checked against what actually comes out.

#### Cell size: a fuzzy minimum

Today every cell needs 50 to 1000 answers. How many pairs of clues sit just below 50 (pairs of different families, 1 to 1000 answers):

| Answers | Pairs | Median well-known answers | Share with 10+ well-known |
|---|---:|---:|---:|
| 20 to 29 | 7,778 | 6 | 23% |
| 30 to 39 | 5,680 | 8 | 41% |
| 40 to 49 | 4,303 | 10 | 55% |
| 50 to 99 | 11,084 | 14 | 74% |
| 100 to 1000 | 12,461 | 30 | 90% |

("Well-known" = in the AniList top 500.)

Proposal: each grid draws its own minimum, `50 − d`, with `d` from an exponential distribution with mean 4, capped at 20:

| Minimum | Chance per grid |
|---|---:|
| 46 to 50 | about 67% |
| 41 to 45 | about 24% |
| 36 to 40 | about 7% |
| 30 to 35 | about 3% |

- On top of that, at most `MaxLowCells` (default 2) cells per grid may be below 50, so even a low draw doesn't make the whole grid thin.
- Drawn once per grid, from the same `Random` as the rest of generation, so a seeded test is repeatable.
- Config: `MinMatchesPerCell` (50) stays the upper end, new `MinMatchesFloor` (30), `MinMatchesFuzzMean` (4), `MaxLowCells` (2).

#### Cell size: how famous are a cell's answers? (measured)

The real question isn't how many anime fit a cell but how many a player can think of. A "Top 100 most popular" × "Tag: military" cell with 20 answers has 20 famous answers. A tag × tag cell with 60 answers often has 5 famous ones and 55 nobody remembers. The first is easier, but only the second passes today.

My first idea was to let a cell pass on **well-known answers** alone, below the fuzzy minimum, if either:

- at least `MinWellKnownPerCell` (20) of its answers are in the well-known pool, or
- at least `MinWellKnownSmallCell` (5) answers are well-known **and** they make up at least `MinWellKnownShare` (75%) of the cell.

So the absolute floor is 5 answers, and only for cells that are almost all famous ("Top 100 most popular" × a common tag, for example). The share condition matters: "5 famous answers" alone would let through 19,188 extra cells, mostly tag pairs with 40 answers of which 5 are famous, which would make ordinary cells much thinner.

| Famous rule | Extra cells below 50 |
|---|---:|
| 20+ famous | 1,103 |
| **20+ famous, or 5+ famous at 75%+ share** | **2,323** (Popular+Tag 623, Tag+Tag 944, Tag+Top 404) |
| 20+ famous, or 5+ famous at 90%+ share | 1,620 |
| 5+ famous, any share | 19,188 | The well-known pool is the one the tag filter already uses (AniList top 500, or the top 3000 rated when AniList is down).

Which clues have mostly famous answers:

| Clue | Share of its answers in the top 500 |
|---|---:|
| Popular 100 / 250 / 500 | 100% |
| Tag: canon filler, coming-of-age, idealism | 50 to 56% |
| Top 250 rated | 40% |
| Rated 8.5+ | 38% |
| Tag: awards, just as planned, factions | 34 to 37% |
| Top 100 rated, Rated 8.0+ | 30 to 31% |

What it adds, by the 20 well-known threshold:

| Rule | New pairs | Mostly |
|---|---:|---|
| 15+ well-known | 2,607 | Tag+Tag 1,525, Popular+Tag 468, Tag+Top 327 |
| **20+ well-known** | **1,103** | Popular+Tag 393, Tag+Tag 346, Tag+Top 200, Score+Tag 119 |
| 25+ well-known | 583 | Popular+Tag 306, Tag+Tag 102, Tag+Top 99 |

At 20, about a third of the new cells involve a popularity clue, which is what "Top 100 needs a lower cutoff" was after. Partners (clues it can share a cell with) go from 24 to 122 for Popular 100 and from 97 to 277 for Popular 250, for example "military", "love triangle" and "shapeshifting" (20 famous answers each). Clues with obscure answers gain nothing: Outside the top 500, honorific titles and 100+ episodes stay where they were.

**"Top 50 rated" looked obscure because of a bug.** `Top` ranks every anime that has a score, including ones that haven't aired. Unaired shows carry hype scores from a handful of votes, so 40 of today's top 50 are `UPCOMING` (for example "The One Piece" and "Bocchi the Rock! 2nd Season"), and only 7 are in the popularity top 500. Ranking only finished anime gives Frieren, Fullmetal Alchemist: Brotherhood, Steins;Gate, Code Geass R2, Hunter x Hunter, Koe no Katachi and so on: 29 of the top 50 and 59 of the top 100 are then in the popularity top 500. The `Score` thresholds have the same problem, since unaired shows sit at the very top.

#### Cell size: Popular Knowledge Boost (chosen)

The famous-answer count above is a measurement. The rule the generator uses is a hand-set **Popular Knowledge Boost** per clue: how much its answers are things most players know. You know which clues make guessing easy better than a formula does, and a booster can be read and tuned in config.

- Every clue has a `PopularKnowledgeBoost` factor, default 1. Lower means "answers are obvious, the cell may be smaller".
- A cell's minimum is `max(AbsoluteMinMatches, gridMinimum × factor)`, where `factor` is the **lower** of the two clues' factors. The more obvious clue decides, and two boosted clues don't multiply each other down to nothing.
- `AbsoluteMinMatches` is 5.
- Config: `Restrictions:PopularKnowledgeBoosts`, keyed by type (`"Popular": 0.5`) or by exact clue (`"Popular:100": 0.1`). Exact wins over type.
- Cells under 50 still count toward `MaxLowCells`.
- A clue marked `NoBoost` keeps its cells at the normal minimum, whatever the other clue is. "Outside the top 500" is the first: it is the opposite of popular knowledge, so it cancels any boost. See the comparison below for why.

Starting values (to check against real grids once the rating fix is in):

| Clue | Factor | Minimum when the grid draws 50 |
|---|---:|---:|
| Top 100 most popular | 0.1 | 5 |
| Top 250 most popular | 0.3 | 15 |
| Top 500 most popular | 0.5 | 25 |
| Top 10 rated | 0.1 | 5 |
| Top 50 rated | 0.2 | 10 |
| Top 100 rated | 0.4 | 20 |
| Top 250 rated | 0.7 | 35 |
| Rated 9.0+ | 0.2 | 10 |
| Rated 8.5+ | 0.5 | 25 |
| Everything else | 1 | 50 (fuzzed) |

Tags, studios, titles, episodes and "Outside the top 500" stay at 1. A tag can get a booster too if it turns out to be famous-heavy ("Tag:canon filler" is 56% top 500), but none start with one.

**The famous-answer numbers become the tuning tool.** The pool report (task 11) shows, for each clue, what share of its answers are famous and how many partners a factor would give it. That's how to pick a factor, not a rule the generator applies.

#### Boosters vs. the famous-answer rule, side by side

Both rules applied to every clue pair, with the rating fix in, the grid minimum at 50, and the booster values above. ★ = in the AniList top 500.

- **Both allow 846 small cells**, mostly "Top N popular" × tag (616) and "Top N rated" × tag (136). That's the core both systems were meant for.
- **Only boosters allow 48**, and some of them are surprises:
  - *Booster meets an anti-booster.* "Top 50 rated × Outside the top 500" has 21 answers and none is famous: Gintama seasons, Chinese donghua, "Boku no Kokoro no Yabai Yatsu 2nd Season". "Rated 8.5+ × Outside the top 500" has 44. The booster lowers the minimum because "Top 50 rated" is usually obvious, but the other clue removes exactly the obvious answers. **Fix:** a clue can be marked `NoBoost` ("Outside the top 500", maybe titles), which keeps the cell at the normal minimum.
  - *Franchises fill small cells.* "Top 50 rated × Tag: found family" has 10 answers: ★Frieren, ★Frieren 2nd Season, ★Fruits Basket: The Final, then 3-gatsu no Lion 2nd Season and six Gintama entries. Top-rated lists are full of sequels, so a booster cell can mostly be "any season of one show". Easy, but not in the way the booster intended.
  - *Small but fine.* "Top 10 rated × Tag: psychological" has 5 answers: ★AoT S3 Part 2, ★Steins;Gate, ★Frieren, ★Code Geass R2 and Milgram Dainishin. Even after the rating fix, the top 10 still holds two shows almost nobody has heard of, because a few hundred enthusiastic votes are enough.
- **Only the famous-answer rule allows 1,775**, in two kinds:
  - *Tiny tag × tag cells with famous answers (944).* "Tag: orphans × Tag: kidnapping": 5 answers, all famous (★Fire Force, ★Bungou Stray Dogs, its 2nd season, ★Made in Abyss Movie 3, ★Seirei Gensouki). Famous, but nobody knows which famous shows carry both tags, so this is a very hard cell. Boosters never allow it, which is right.
  - *Rating clue × a "prestige" tag (around 750).* "Tag: award winning × Top 100 rated" (13, all famous: ★Koe no Katachi, ★Kimi no Na wa., ★Spirited Away …), "Tag: splatter & gore × Rated 8.5+" (11, all famous: ★AoT, ★Vinland Saga, ★Hunter x Hunter …). These are good cells that boosters miss, because "Rated 8.5+" is only boosted to 25. Lowering that factor would let them in, together with weaker ones.
- **Two boosted clues together** stay sane because the lower factor wins: "Top 10 rated × Top 250 most popular" has 7 answers, all famous, and "Top 50 rated × Top 100 most popular" has 12 (★Death Note, ★Hunter x Hunter, ★FMA: Brotherhood …). Pretty easy, but not silly.

Takeaway: boosters are predictable and rule out the "famous but impossible" tag pairs. They need the `NoBoost` guard, and they miss some good rating × tag cells unless the rating factors are lowered.

Other ways I looked at and didn't pick:

- **Famous-answer rule in the generator** (a cell passes with 20+ famous answers, or 5+ famous making up 75% of it). It works without hand-tuning and covers famous-heavy tags automatically, but it's harder to predict and to explain. It could come back later as an automatic booster, if hand-set factors turn out to miss cases.
- **Famous answers count 5x** (`obscure + 5 × famous ≥ 50`): 13,684 new pairs, mostly ordinary tag pairs. Too loose.

How it works in `IsViable`:

```
factor  = min(Factor(columnClue), Factor(rowClue))     // 1 unless boosted
minimum = max(AbsoluteMinMatches, gridMinimum × factor) // gridMinimum: fuzzy, 30 to 50
viable  = minimum ≤ n ≤ MaxMatchesPerCell
```

A cell is "low" when `n < 50`. `TrySelect` counts low cells and rejects a pick that would go over `MaxLowCells`. The viability cache keys stay the same, because the grid minimum is fixed for one generation run.

## Tasks

1. **Keep `status`.** Done separately (the launch cutoff work on `dev`): `AnimeInfo` has the status, and unaired anime plus recently started airing ones are dropped from the playable pool. Build on that.
2. **Fix the rating rank (bug, ships first).** Still needed after the launch cutoff: `OfflineAnimeRepository` still ranks *all* scored anime, so unaired shows keep taking ranks; the cutoff only hides them, which leaves "Top 50 rated" with about 10 playable anime. Rank only playable (or only `FINISHED`) anime, and `Score` should only match the same set (ongoing ones are open to discussion). Tests: an upcoming anime with score 9.5 gets no rank and matches no `Score` threshold. Old grids with `Top`/`Score` regrade against the fixed rank, which is the point.
3. **Episode count changes.** New `FiftyPlus` member, ongoing rule for the bounded ranges, stop generating `Long` (keep it loadable), new labels and descriptions. Tests: an ongoing 12-episode show matches no bounded range; One Piece matches 50+ and 100+; an old grid with `Long` still deserializes and grades.
4. **Title traits.** Compute `TitleTraits` flags at load time. Unit tests per trait with real titles, including the edge cases: "Steins;Gate" and "Toradora!" are one word, "Mob Psycho 100" and "Hunter x Hunter (2011)" have a number, "Sword Art Online II" has a roman numeral, "Kaguya-sama wa …" and "Komi-san wa, …" have an honorific.
5. **`TitleTrait` and `TitleStartsWith` restrictions.** Family `Title` (limited), candidates in `BuildCandidates`, the letter filter, labels, descriptions, serializer round-trip tests.
6. **Popularity known.** `AnimeInfo.PopularityKnown`, set in `OfflineAnimeRepository`. Test that `Unpopular` matches nothing with no list.
7. **`Unpopular`.** Restriction, candidate (only while the list is loaded), label, description, tests with a fake `IAnimePopularity`.
8. **Merge families.** `Popular` and `Unpopular` move into the `Rating` family (or rename it `Reputation`; the enum value is never stored, so renaming is safe). The family check in `FitsComposition` gets one allowed pair: a rating clue with `Unpopular`. Tests: no generated grid has two of `Score`, `Top`, `Popular`; a rating clue with `Unpopular` is allowed; `Popular` with `Unpopular` never is.
9. **Per-type weights.** In `Generate`, divide each candidate's weight by the number of candidates of its type. New defaults in `RestrictionOptions.TypeWeights`. Add `Title` to `IsLimitedToOnePerGrid`. Statistical test: over 500 seeded grids, tags average well under the cap and every enabled type appears.
10. **Fuzzy minimum.** Draw the grid minimum once per run (`MinMatchesPerCell`, `MinMatchesFloor`, `MinMatchesFuzzMean`). Count cells below 50 in `TrySelect` and enforce `MaxLowCells`. Pass the options through `DailyPuzzleOptions`. Tests: with a seeded `Random` the draw is repeatable; no grid has more low cells than allowed; no cell is below the floor.
11. **Boosters.** `PopularKnowledgeBoost` lookup from `Restrictions:PopularKnowledgeBoosts` (exact clue, then type, then 1), `AbsoluteMinMatches`, used in `IsViable`. Tests: "Top 100 most popular" × a tag with 6 answers passes; a tag × tag cell with 6 answers doesn't; two boosted clues use the lower factor, not the product.
12. **Pool report.** An admin endpoint (or test helper) that prints, for every candidate, All / Top 500 / Partners like the tables above, the share of famous answers, partners at its current booster, and the type mix of the last 100 generated grids. This is the measuring script turned into code, so thresholds and weights can be retuned when the data changes.
13. **Try it.** Generate 100 grids locally, check the type mix and how often cells go below 50, read the labels on a real grid, fill a few cells by hand.
14. **Plan updates.** Tick task 8 in [plan.md](plan.md) for `EpisodeCount`, add the `Title` family to its table, note the per-type weights, update the How to play page with one line per new clue.

### Status (2026-12-09)

Implemented: tasks 1 to 10 and 12, plus the How to play text. Not done yet: the pool report and type-mix view (task 11).

Found while testing on real data: the backtracking search could spend minutes on one bad order once rare boosted clues were in play, so each attempt now stops after `MaxStepsPerAttempt` (20,000) candidates and reshuffles. 200 grids on the real data: no failures, about 0.7 s each; per grid on average 1.8 tags, 0.8 source, 0.6 format, 0.5 episode, 0.4 decade, 0.4 popular, 0.3 title trait, 0.3 top rated, 0.3 starting letter, 0.2 score, 0.2 outside the top 500, 0.2 studio, 0.1 producer; 9% of cells below 50, smallest 5.

## Done when

- Grids sometimes contain an episode, title or "outside the top 500" clue, never two title clues, never two from the same family, and never a rating clue together with a "Top N popular" clue ("Outside the top 500" may pair with a rating clue).
- Tags no longer fill three slots in nearly every grid, and changing one type's weight visibly changes how often it appears.
- Most cells still have 50+ answers. A grid has at most two below 50 and never one below 5. Cells under 30 always involve a boosted clue.
- "Top 100 most popular" shows up noticeably more often than today.
- Every new clue has a label and a tooltip that say exactly what counts (which title, which episodes, which week's ranking).
- An ongoing show never satisfies "One cour" or "Two cours".
- With the AniList list missing, no new grid gets a popularity clue, and "outside the top 500" never accepts everything.
- Old grids, including ones with `Season` and `Long`, still load and grade.

## Open questions

1. **Booster values:** do the starting factors fit your feel (Top 100 popular and Top 10 rated down to 5, Top 50 rated 10, Rated 9.0+ 10, …)? Any other clue you'd boost?
2. **Low cells per grid:** at most 2 below 50, or only 1?
3. **Fuzz strength:** a mean of 4 gives a grid minimum under 40 about 9% of the time and under 35 about 3%. Stronger or weaker?
4. **Per-type weights:** do the defaults (Tag 6, Format/BasedOn/Decade/Top 3, Episodes/Popular 2, Title 1.5, the rest 1 or lower) match the mix you want? With them, tags drop from 3 per grid to about 1.6.
