import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { DateOnly } from '@microsoft/kiota-abstractions';
import { AdminUnlisted } from './admin/admin-unlisted';
import { ApiService } from './core/api.service';
import { GamePage } from './grid/game-page';

const wait = (ms: number) => new Promise((resolve) => setTimeout(resolve, ms));
const text = (el: Element) => el.textContent?.replace(/\s+/g, ' ') ?? '';
const button = (el: HTMLElement, label: string) =>
  [...el.querySelectorAll('button')].find((b) => b.textContent?.trim() === label)!;

async function settle(fixture: { whenStable(): Promise<unknown> }) {
  await wait(0);
  await fixture.whenStable();
}

const unlistedState = {
  date: null,
  today: new DateOnly({ year: 2026, month: 12, day: 10 }),
  nextGridAt: new Date('2026-12-11T00:00:00Z'),
  size: 3,
  guessCount: 0,
  isFinished: false,
  unlistedId: 'abcdefghijklmnopqrstuv',
  unlistedName: 'Winter cup',
  columns: [{ label: 'A' }, { label: 'B' }, { label: 'C' }],
  rows: [{ label: 'D' }, { label: 'E' }, { label: 'F' }],
  cells: Array.from({ length: 9 }, (_, index) => ({ index })),
};

describe('GamePage on a special grid', () => {
  it('loads the grid by its link, shows its name, and says it does not count', async () => {
    const getGrid = vi.fn().mockResolvedValue(unlistedState);
    TestBed.configureTestingModule({ providers: [provideRouter([]), { provide: ApiService, useValue: { getGrid } }] });
    const fixture = TestBed.createComponent(GamePage);
    fixture.componentRef.setInput('id', 'abcdefghijklmnopqrstuv');
    await settle(fixture);
    const el = fixture.nativeElement as HTMLElement;

    expect(getGrid).toHaveBeenCalledWith({ unlisted: 'abcdefghijklmnopqrstuv' });
    const status = text(el.querySelector('.status')!);
    expect(status).toContain('Winter cup');
    expect(status).not.toContain('Next in');
    expect(status).not.toContain('Archive');
    expect(text(el)).toContain("doesn't count for your stats, streaks or the leaderboard");
    expect(text(el)).toContain("Play today's grid");
  });

  it('sends guesses and give-ups for the special grid', async () => {
    const getGrid = vi.fn().mockResolvedValue({ ...unlistedState, unlistedName: null });
    const giveUp = vi.fn().mockResolvedValue({ ...unlistedState, isFinished: true, gaveUp: true });
    const reveal = vi.fn().mockResolvedValue({ cells: [] });
    TestBed.configureTestingModule({
      providers: [provideRouter([]), { provide: ApiService, useValue: { getGrid, giveUp, reveal } }],
    });
    const fixture = TestBed.createComponent(GamePage);
    fixture.componentRef.setInput('id', 'abcdefghijklmnopqrstuv');
    await settle(fixture);
    const el = fixture.nativeElement as HTMLElement;
    expect(text(el.querySelector('.status')!)).toContain('Special grid');

    button(el, 'Give up').click();
    await fixture.whenStable();
    button(el, 'Yes, give up').click();
    await settle(fixture);

    expect(giveUp).toHaveBeenCalledWith({ unlisted: 'abcdefghijklmnopqrstuv' });
    expect(reveal).toHaveBeenCalledWith({ unlisted: 'abcdefghijklmnopqrstuv' });
    expect(button(el, 'Copy link')).toBeTruthy();
  });
});

describe('AdminUnlisted', () => {
  const grid = {
    gridId: 'g1',
    linkId: 'abcdefghijklmnopqrstuv',
    createdAt: new Date('2026-12-10T12:00:00Z'),
    name: 'Winter cup',
    columns: [{ label: 'A' }],
    rows: [{ label: 'D' }],
    cells: [{ index: 0, possibleMatches: 42, difficulty: 30 }],
    stats: { players: 3, finished: 2, gaveUp: 1 },
    difficulty: 30,
  };

  it('lists special grids with their link and play counts', async () => {
    const unlistedGrids = vi.fn().mockResolvedValue([grid]);
    TestBed.configureTestingModule({ providers: [provideRouter([]), { provide: ApiService, useValue: { unlistedGrids } }] });
    const fixture = TestBed.createComponent(AdminUnlisted);
    await fixture.whenStable();
    const el = fixture.nativeElement as HTMLElement;

    const article = el.querySelector('article')!;
    expect(text(article)).toContain('Winter cup');
    expect(text(article)).toContain('3 played · 2 finished · 1 gave up');
    expect((article.querySelector('input.url') as HTMLInputElement).value).toBe(
      'https://anime-grid.aris.moe/g/abcdefghijklmnopqrstuv',
    );
    expect(article.querySelector('td')?.textContent?.trim()).toBe('42');
  });

  it('creates a named hardest grid', async () => {
    const unlistedGrids = vi.fn().mockResolvedValueOnce([]).mockResolvedValue([grid]);
    const createUnlistedGrid = vi.fn().mockResolvedValue(grid);
    TestBed.configureTestingModule({
      providers: [provideRouter([]), { provide: ApiService, useValue: { unlistedGrids, createUnlistedGrid } }],
    });
    const fixture = TestBed.createComponent(AdminUnlisted);
    await fixture.whenStable();
    const el = fixture.nativeElement as HTMLElement;
    expect(text(el)).toContain('No special grids yet.');

    const select = el.querySelector('.generation select') as HTMLSelectElement;
    select.value = 'Hardest';
    select.dispatchEvent(new Event('change'));
    const name = el.querySelector('.generation input.name-input') as HTMLInputElement;
    name.value = '  Winter cup ';
    name.dispatchEvent(new Event('input'));
    await fixture.whenStable();

    button(el, 'Create hardest grid').click();
    await settle(fixture);
    expect(createUnlistedGrid).toHaveBeenCalledWith('Winter cup', { mode: 'Hardest', minMatches: undefined });
    expect(text(el.querySelector('[role=status]')!)).toContain('Made “Winter cup”, a hardest special grid (difficulty 30/100).');
    expect(el.querySelectorAll('article').length).toBe(1);
  });

  it('renames a grid and turns off its link after confirming', async () => {
    const unlistedGrids = vi.fn().mockResolvedValue([grid]);
    const renameUnlistedGrid = vi.fn().mockResolvedValue(undefined);
    const deleteUnlistedGrid = vi.fn().mockResolvedValue(undefined);
    TestBed.configureTestingModule({
      providers: [
        provideRouter([]),
        { provide: ApiService, useValue: { unlistedGrids, renameUnlistedGrid, deleteUnlistedGrid } },
      ],
    });
    const fixture = TestBed.createComponent(AdminUnlisted);
    await fixture.whenStable();
    const el = fixture.nativeElement as HTMLElement;

    button(el, 'Rename').click();
    await fixture.whenStable();
    const input = el.querySelector('article input.name-input') as HTMLInputElement;
    input.value = 'Winter cup finals';
    button(el, 'Save name').click();
    await settle(fixture);
    expect(renameUnlistedGrid).toHaveBeenCalledWith('g1', 'Winter cup finals');
    expect(text(el.querySelector('[role=status]')!)).toContain('Renamed it to “Winter cup finals”.');

    button(el, 'Turn off…').click();
    await fixture.whenStable();
    expect(deleteUnlistedGrid).not.toHaveBeenCalled();
    expect(text(el)).toContain('Its 3 plays stay in the database.');
    button(el, 'Turn off link').click();
    await settle(fixture);
    expect(deleteUnlistedGrid).toHaveBeenCalledWith('g1');
  });
});
