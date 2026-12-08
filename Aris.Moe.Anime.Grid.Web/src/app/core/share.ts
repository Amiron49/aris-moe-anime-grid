import { GridStateDto } from '../api/models';
import { animeOf, emojiFor } from './tiers';

export const siteUrl = 'https://anime-grid.aris.moe';

/**
 * A spoiler-free summary of a finished grid: the date, one emoji row per grid row, score, mistakes and guesses.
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

  return [`Anime Grid ${grid.date?.toString() ?? ''}`, ...rows, summary, siteUrl].join('\n');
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
