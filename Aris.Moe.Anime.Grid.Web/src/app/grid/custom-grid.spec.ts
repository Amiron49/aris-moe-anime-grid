import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { DateOnly } from '@microsoft/kiota-abstractions';
import { GridStateDto } from '../api/models';
import { ApiService } from '../core/api.service';
import { buildShareText } from '../core/share';
import { GamePage } from './game-page';

const text = (el: Element) => el.textContent?.replace(/\s+/g, ' ') ?? '';
const wait = (ms: number) => new Promise((resolve) => setTimeout(resolve, ms));

function customGrid(extra: Partial<GridStateDto> = {}): GridStateDto {
  return {
    date: null,
    today: new DateOnly({ year: 2026, month: 12, day: 10 }),
    link: 'abcdefghijklmnopqrstuv',
    name: 'Friday night',
    size: 3,
    guessCount: 0,
    mistakeCount: 0,
    isFinished: false,
    gaveUp: false,
    totalScore: 0,
    maxScore: 900,
    columns: [{ label: 'A' }, { label: 'B' }, { label: 'C' }],
    rows: [{ label: 'D' }, { label: 'E' }, { label: 'F' }],
    cells: Array.from({ length: 9 }, (_, index) => ({ index })),
    ...extra,
  };
}

describe('Custom grid page', () => {
  it('loads the grid of the link, says it is not ranked, and gives up through the link', async () => {
    const getGrid = vi.fn().mockResolvedValue(customGrid());
    const giveUp = vi.fn().mockResolvedValue(customGrid({ isFinished: true, gaveUp: true }));
    const reveal = vi.fn().mockResolvedValue({ date: null, cells: [] });
    TestBed.configureTestingModule({
      providers: [provideRouter([]), { provide: ApiService, useValue: { getGrid, giveUp, reveal } }],
    });
    const fixture = TestBed.createComponent(GamePage);
    fixture.componentRef.setInput('link', 'abcdefghijklmnopqrstuv');
    await wait(0);
    await fixture.whenStable();
    const el = fixture.nativeElement as HTMLElement;

    expect(getGrid).toHaveBeenCalledWith(undefined, 'abcdefghijklmnopqrstuv');
    expect(text(el.querySelector('.status')!)).toContain('Custom grid · Friday night');
    expect(text(el.querySelector('.status')!)).toContain('Not part of stats or rankings');
    expect(text(el.querySelector('.status')!)).not.toContain('Next in');
    expect(text(el)).toContain("Play today's grid");

    [...el.querySelectorAll('button')].find((b) => b.textContent?.trim() === 'Give up')!.click();
    await fixture.whenStable();
    [...el.querySelectorAll('button')].find((b) => b.textContent?.trim() === 'Yes, give up')!.click();
    await wait(0);
    await fixture.whenStable();

    expect(giveUp).toHaveBeenCalledWith(undefined, 'abcdefghijklmnopqrstuv');
    expect(reveal).toHaveBeenCalledWith(undefined, 'abcdefghijklmnopqrstuv');
  });

  it('shares the grid name and the link to play it', () => {
    const lines = buildShareText(customGrid({ isFinished: true, shareId: null })).split('\n');
    expect(lines[0]).toBe('Anime Grid · Friday night');
    expect(lines.at(-1)).toBe('https://anime-grid.aris.moe/g/abcdefghijklmnopqrstuv');

    const untitled = buildShareText(customGrid({ name: null, isFinished: true })).split('\n');
    expect(untitled[0]).toBe('Anime Grid · Custom grid');
  });
});
