# Sharing

## Goal

After finishing, a player can copy a short, spoiler-free summary of their result and post it anywhere, which is the main way daily puzzle games spread.

## Depends on

- Gameplay and scoring: per-cell tier, total score, guess count.
- Frontend: the result screen.

## Current state

Nothing yet.

## Decisions

- **Identifier in the share text:** the date.
- **Emoji:** vary by rarity. Emoji only, no images for now.
- **Public name and domain:** `anime-grid.aris.moe`.

## Design

### Share text

Built in the frontend from `GridStateDto` (no extra endpoint needed):

```
Anime Grid 2026-12-08
🟥🟩🟨
🟩💎🟩
⬜🟨🟩
Score 412 · 11 guesses
https://anime-grid.aris.moe
```

- One emoji row per grid row, using the tier emoji from the gameplay plan (🟩 common, 🟨 uncommon, 🟥 rare, 💎 very rare, ⬜ empty).
- If the player gave up, add `(gave up)` after the guess count.
- No titles, labels, or restrictions, so it never spoils the puzzle.
- The date is the puzzle date (archive plays show the puzzle's date, not today).

### Sharing actions

- On devices with `navigator.share`, the button opens the native share sheet with the text.
- Otherwise, copy to clipboard with `navigator.clipboard.writeText` and show "Copied".

### Link previews

Static tags in `index.html`:

- `og:title` "Anime Grid", `og:description` "A daily anime puzzle. Fill the grid with anime that match each row and column.", `og:url` `https://anime-grid.aris.moe`, `og:image` a static 1200x630 PNG, `twitter:card` `summary_large_image`.

## Tasks

1. **Share text builder.** A pure function `buildShareText(grid: GridStateDto): string` with unit tests (full grid, gave up, 3x3 and 4x4).
2. **Share button.** On the result screen, with the native share and clipboard fallback.
3. **Meta tags.** OG and Twitter tags in `index.html`, plus a simple black and white preview image in `public/`.

## Done when

- Finishing a grid and tapping Share produces text like the example on both desktop and phone.
- Pasting `https://anime-grid.aris.moe` into Discord or a messenger shows a preview card.
