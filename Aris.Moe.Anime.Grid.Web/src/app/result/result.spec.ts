import { TestBed } from '@angular/core/testing';
import { GridStateDto, RevealDto, RevealExampleDto } from '../api/models';
import { ResultComponent } from './result';

const grid: GridStateDto = {
  size: 1,
  columns: [{ label: 'TV' }],
  rows: [{ label: '2010s' }],
  cells: [{ index: 0, anime: null, isPlaceholder: false }],
  guessCount: 1,
  mistakeCount: 0,
  isFinished: true,
  gaveUp: true,
  totalScore: 0,
  maxScore: 100,
};

const example = (id: number, score: number, obscure: boolean): RevealExampleDto => ({
  id,
  title: `Anime ${id}`,
  coverUrl: null,
  score,
  tier: score >= 50 ? 'Rare' : 'Common',
  obscure,
  malId: id,
  aniListId: id + 100,
});

async function render(reveal: RevealDto) {
  const fixture = TestBed.createComponent(ResultComponent);
  fixture.componentRef.setInput('grid', grid);
  fixture.componentRef.setInput('reveal', reveal);
  await fixture.whenStable();
  return fixture.nativeElement as HTMLElement;
}

describe('ResultComponent reveal', () => {
  it('splits the best-known and the most obscure answers with a Worst/Best divider and shows each score', async () => {
    const el = await render({
      cells: [
        {
          index: 0,
          possibleMatches: 120,
          examples: [example(1, 0, false), example(2, 3, false), example(3, 5, false), example(4, 81, true), example(5, 94, true)],
        },
      ],
    });

    const items = Array.from(el.querySelectorAll('.reveal ul > li'));
    expect(items.map((li) => (li.classList.contains('divider') ? '|' : li.querySelector('.title a')?.textContent?.trim()))).toEqual([
      'Anime 1',
      'Anime 2',
      'Anime 3',
      '|',
      'Anime 4',
      'Anime 5',
    ]);
    const divider = el.querySelector('.divider')!.textContent!;
    expect(divider).toContain('↑ Worst');
    expect(divider).toContain('Best');
    expect(divider).toContain('↓');
    expect(items[5].textContent).toContain('94 pts');
    expect(el.querySelector('.only')).toBeNull();
  });

  it('says "The only choices" instead of a divider when the cell has 5 or fewer answers', async () => {
    const el = await render({
      cells: [{ index: 0, possibleMatches: 2, examples: [example(1, 10, false), example(2, 60, false)] }],
    });

    expect(el.querySelector('.only')?.textContent).toContain('The only choices');
    expect(el.querySelector('.divider')).toBeNull();
    expect(el.querySelectorAll('.reveal ul > li').length).toBe(2);
    expect(el.textContent).toContain('60 pts');
  });

  it('links each answer to its MyAnimeList page, with AniList beside it, or to AniList alone', async () => {
    const el = await render({
      cells: [
        {
          index: 0,
          possibleMatches: 2,
          examples: [example(1, 10, false), { ...example(2, 60, false), malId: null }],
        },
      ],
    });

    const items = el.querySelectorAll('.reveal ul > li');
    const first = Array.from(items[0].querySelectorAll('a')).map((a) => a.getAttribute('href'));
    expect(first).toEqual(['https://myanimelist.net/anime/1', 'https://anilist.co/anime/101']);
    expect(items[0].querySelector('a')?.getAttribute('target')).toBe('_blank');
    const second = Array.from(items[1].querySelectorAll('a')).map((a) => a.getAttribute('href'));
    expect(second).toEqual(['https://anilist.co/anime/102']);
  });
});
