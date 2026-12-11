import { GridStateDto } from '../api/models';
import { animeOf, emojiFor } from './tiers';

export const siteUrl = 'https://anime-grid.aris.moe';

/** The page anyone can open to see a finished grid without spoilers. */
export function shareLink(shareId: string): string {
  return `${siteUrl}/r/${shareId}`;
}

/** The link that opens an unlisted grid for anyone to play. */
export function unlistedLink(unlistedId: string): string {
  return `${siteUrl}/g/${unlistedId}`;
}

/**
 * A spoiler-free summary of a finished grid: the date (or the name of an unlisted grid), one emoji row per grid row, score, mistakes and guesses, and
 * the grid's share link once it has one. An unlisted grid links to the grid itself, so others can play it too.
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

  if (grid.unlistedId) {
    const title = grid.unlistedName || (grid.practiceExpiresAt ? 'practice grid' : 'special grid');
    return [`Anime Grid · ${title}`, ...rows, summary, unlistedLink(grid.unlistedId)].join('\n');
  }
  return [`Anime Grid ${grid.date?.toString() ?? ''}`, ...rows, summary, grid.shareId ? shareLink(grid.shareId) : siteUrl].join('\n');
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
