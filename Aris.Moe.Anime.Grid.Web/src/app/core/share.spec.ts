import { DateOnly } from '@microsoft/kiota-abstractions';
import { CellDto, GridStateDto, RarityTier } from '../api/models';
import { buildShareText } from './share';

function grid(size: number, tiers: (RarityTier | null)[], extra: Partial<GridStateDto> = {}): GridStateDto {
  const cells: CellDto[] = tiers.map((tier, index) => ({
    index,
    anime: tier ? { id: index + 1, title: `Anime ${index}`, coverUrl: null } : null,
    score: tier ? 50 : null,
    tier,
    isPlaceholder: false,
  }));
  return {
    date: new DateOnly({ year: 2026, month: 12, day: 8 }),
    size,
    cells,
    columns: [],
    rows: [],
    guessCount: 11,
    mistakeCount: 2,
    isFinished: true,
    gaveUp: false,
    totalScore: 412,
    maxScore: 900,
    ...extra,
  };
}

describe('buildShareText', () => {
  it('writes one emoji row per grid row for a full 3x3 grid', () => {
    const text = buildShareText(
      grid(3, ['Rare', 'Common', 'Uncommon', 'Common', 'VeryRare', 'Common', 'Uncommon', 'Uncommon', 'Common']),
    );

    expect(text).toBe(
      ['Anime Grid 2026-12-08', '🟥🟩🟨', '🟩💎🟩', '🟨🟨🟩', 'Score 412 · 2 mistakes · 11 guesses', 'https://anime-grid.aris.moe'].join(
        '\n',
      ),
    );
  });

  it('marks empty cells and notes when the player gave up', () => {
    const text = buildShareText(
      grid(3, [null, 'Common', 'Uncommon', 'Common', null, null, null, null, 'Rare'], { gaveUp: true, guessCount: 1, mistakeCount: 1 }),
    );

    const lines = text.split('\n');
    expect(lines.slice(1, 4)).toEqual(['⬜🟩🟨', '🟩⬜⬜', '⬜⬜🟥']);
    expect(lines[4]).toBe('Score 412 · 1 mistake · 1 guess (gave up)');
  });

  it('handles 4x4 grids and cells sent out of order', () => {
    const base = grid(4, Array.from({ length: 16 }, (_, i) => (i % 2 ? 'Common' : 'Rare')));
    base.cells = [...(base.cells ?? [])].reverse();

    const lines = buildShareText(base).split('\n');
    expect(lines.slice(1, 5)).toEqual(['🟥🟩🟥🟩', '🟥🟩🟥🟩', '🟥🟩🟥🟩', '🟥🟩🟥🟩']);
  });

  it('never contains titles or labels', () => {
    const g = grid(3, Array<RarityTier>(9).fill('Common'));
    g.columns = [{ label: 'Studio: MAPPA', description: '' }];
    const text = buildShareText(g);
    expect(text).not.toContain('Anime 0');
    expect(text).not.toContain('MAPPA');
  });
});

describe('share link', () => {
  it('ends the share text with the grid’s own link once it has one', () => {
    const text = buildShareText(grid(3, Array<RarityTier>(9).fill('Common'), { shareId: 'abcdefghijklmnopqrstuv' }));
    expect(text.split('\n').at(-1)).toBe('https://anime-grid.aris.moe/r/abcdefghijklmnopqrstuv');
  });

  it('names an unlisted grid as a special grid and links to the grid itself', () => {
    const text = buildShareText(
      grid(3, ['Rare', 'Common', 'Uncommon', 'Common', 'VeryRare', 'Common', 'Uncommon', 'Uncommon', 'Common'], {
        date: null,
        shareId: null,
        unlistedId: 'abcdefghijklmnopqrstuv',
      }),
    );

    const lines = text.split('\n');
    expect(lines[0]).toBe('Anime Grid · special grid');
    expect(lines[5]).toBe('https://anime-grid.aris.moe/g/abcdefghijklmnopqrstuv');

    const named = buildShareText(grid(1, ['Rare'], { date: null, unlistedId: 'x', unlistedName: 'Winter cup' }));
    expect(named.split('\n')[0]).toBe('Anime Grid · Winter cup');
  });
});
