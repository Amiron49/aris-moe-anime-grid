import { GridStateDto } from '../api/models';
import { animeOf, emojiFor } from './tiers';

export const siteUrl = 'https://anime-grid.aris.moe';

/** The page anyone can open to see a finished grid without spoilers. */
export function shareLink(shareId: string): string {
  return `${siteUrl}/r/${shareId}`;
}

/** Where anyone can play a custom grid. */
export function customGridLink(link: string): string {
  return `${siteUrl}/g/${link}`;
}

/** "Anime Grid 2026-12-08" for a day's grid, "Anime Grid · Name" (or "Anime Grid · Custom grid") for a custom one. */
export function gridTitle(grid: GridStateDto): string {
  if (grid.link) return `Anime Grid · ${grid.name || 'Custom grid'}`;
  return `Anime Grid ${grid.date?.toString() ?? ''}`;
}

/**
 * A spoiler-free summary of a finished grid: the date (or a custom grid's name), one emoji row per grid row, score,
 * mistakes and guesses, and a link: the result's share link, or for a custom grid the link to play it.
 */
export function buildShareText(grid: GridStateDto): string {
  const size = grid.size ?? 0;
  const cells = [...(grid.cells ?? [])].sort((a, b) => (a.index ?? 0) - (b.index ?? 0));
  const rows: string[] = [];
  for (let row = 0; row < size; row++) {
    let line = '';
    for (let column = 0; column < size; column++) {
      const cell = cells[row * size + column];
      line += emojiFor(animeOf(cell) ? cell.tier : null);
    }
    rows.push(line);
  }

  const guesses = grid.guessCount ?? 0;
  const mistakes = grid.mistakeCount ?? 0;
  let summary =
    `Score ${grid.totalScore ?? 0} · ${mistakes} ${mistakes === 1 ? 'mistake' : 'mistakes'}` +
    ` · ${guesses} ${guesses === 1 ? 'guess' : 'guesses'}`;
  if (grid.gaveUp) summary += ' (gave up)';

  const link = grid.link ? customGridLink(grid.link) : grid.shareId ? shareLink(grid.shareId) : siteUrl;
  return [gridTitle(grid), ...rows, summary, link].join('\n');
}

/** Copies text to the clipboard. */
export async function copyText(text: string): Promise<boolean> {
  try {
    await globalThis.navigator?.clipboard.writeText(text);
    return true;
  } catch {
    return false;
  }
}

/** Opens the native share sheet when there is one, otherwise copies. Returns what happened. */
export async function shareText(text: string): Promise<'shared' | 'copied' | 'failed'> {
  const nav = globalThis.navigator as Navigator | undefined;
  try {
    if (nav?.share && (!nav.canShare || nav.canShare({ text }))) {
      await nav.share({ text });
      return 'shared';
    }
  } catch (e) {
    // The person closed the share sheet: fall through to copying only for real failures.
    if ((e as DOMException)?.name === 'AbortError') return 'failed';
  }
  try {
    await nav?.clipboard.writeText(text);
    return 'copied';
  } catch {
    return 'failed';
  }
}
