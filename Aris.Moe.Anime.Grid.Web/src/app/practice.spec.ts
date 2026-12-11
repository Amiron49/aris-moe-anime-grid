import { TestBed } from '@angular/core/testing';
import { Router, provideRouter } from '@angular/router';
import { DateOnly } from '@microsoft/kiota-abstractions';
import { ApiService } from './core/api.service';
import { buildShareText } from './core/share';
import { GamePage } from './grid/game-page';
import { PracticePage } from './practice/practice-page';

const wait = (ms: number) => new Promise((resolve) => setTimeout(resolve, ms));
const text = (el: Element) => el.textContent?.replace(/\s+/g, ' ') ?? '';
const button = (el: HTMLElement, label: string) =>
  [...el.querySelectorAll('button')].find((b) => b.textContent?.trim() === label)!;

async function settle(fixture: { whenStable(): Promise<unknown> }) {
  await wait(0);
  await fixture.whenStable();
}

const inHours = (hours: number) => new Date(Date.now() + hours * 3600_000);

const practiceState = {
  date: null,
  today: new DateOnly({ year: 2026, month: 12, day: 11 }),
  nextGridAt: new Date('2026-12-12T00:00:00Z'),
  size: 3,
  guessCount: 0,
  isFinished: false,
  unlistedId: 'abcdefghijklmnopqrstuv',
  unlistedName: null,
  practiceExpiresAt: inHours(5),
  columns: [{ label: 'A' }, { label: 'B' }, { label: 'C' }],
  rows: [{ label: 'D' }, { label: 'E' }, { label: 'F' }],
  cells: Array.from({ length: 9 }, (_, index) => ({ index })),
};

describe('GamePage on a practice grid', () => {
  it('says it is a practice grid, when it is deleted, and that it does not count', async () => {
    const getGrid = vi.fn().mockResolvedValue(practiceState);
    TestBed.configureTestingModule({ providers: [provideRouter([]), { provide: ApiService, useValue: { getGrid } }] });
    const fixture = TestBed.createComponent(GamePage);
    fixture.componentRef.setInput('id', 'abcdefghijklmnopqrstuv');
    await settle(fixture);
    const el = fixture.nativeElement as HTMLElement;

    expect(getGrid).toHaveBeenCalledWith({ unlisted: 'abcdefghijklmnopqrstuv' });
    const status = text(el.querySelector('.status')!);
    expect(status).toContain('Practice grid');
    expect(status).toMatch(/Deleted in 4h 59m|Deleted in 5h 00m/);
    expect(text(el)).toContain("doesn't count for your stats, streaks or the leaderboard");
    expect(el.querySelector('a[href="/practice"]')).toBeTruthy();
  });

  it('shares as a practice grid', () => {
    const share = buildShareText({ ...practiceState, isFinished: true, totalScore: 100, maxScore: 675 });
    expect(share).toContain('Anime Grid · practice grid');
    expect(share).toContain('/g/abcdefghijklmnopqrstuv');
  });
});

describe('PracticePage', () => {
  const grids = [
    {
      linkId: 'abcdefghijklmnopqrstuv',
      createdAt: new Date('2026-12-11T12:00:00Z'),
      expiresAt: inHours(20),
      filled: 3,
      slots: 9,
      isFinished: false,
      score: 140,
    },
    {
      linkId: 'bbcdefghijklmnopqrstuv',
      createdAt: new Date('2026-12-11T10:00:00Z'),
      expiresAt: inHours(18),
      filled: 0,
      slots: 9,
      isFinished: false,
      score: 0,
    },
  ];

  it('lists the practice grids with their progress', async () => {
    const practiceGrids = vi.fn().mockResolvedValue({ grids, maxGrids: 10, lifetimeHours: 24, enabled: true });
    TestBed.configureTestingModule({
      providers: [provideRouter([]), { provide: ApiService, useValue: { practiceGrids } }],
    });
    const fixture = TestBed.createComponent(PracticePage);
    await settle(fixture);
    const el = fixture.nativeElement as HTMLElement;

    expect(text(el)).toContain('deleted 24 hours after you make it');
    const items = [...el.querySelectorAll('.grids li')].map(text);
    expect(items[0]).toContain('Continue');
    expect(items[0]).toContain('3/9 filled');
    expect(items[0]).toContain('140 points');
    expect(items[1]).toContain('Play');
    expect(items[1]).not.toContain('points');
    expect(el.querySelector('a[href="/g/abcdefghijklmnopqrstuv"]')).toBeTruthy();
    expect(button(el, 'New practice grid').disabled).toBe(false);
  });

  it('makes a new grid and opens it', async () => {
    const practiceGrids = vi.fn().mockResolvedValue({ grids: [], maxGrids: 10, lifetimeHours: 24, enabled: true });
    const createPracticeGrid = vi.fn().mockResolvedValue({ linkId: 'newgridnewgridnewgrid1' });
    TestBed.configureTestingModule({
      providers: [provideRouter([]), { provide: ApiService, useValue: { practiceGrids, createPracticeGrid } }],
    });
    const navigate = vi.spyOn(TestBed.inject(Router), 'navigate').mockResolvedValue(true);
    const fixture = TestBed.createComponent(PracticePage);
    await settle(fixture);

    button(fixture.nativeElement, 'New practice grid').click();
    await settle(fixture);

    expect(createPracticeGrid).toHaveBeenCalled();
    expect(navigate).toHaveBeenCalledWith(['/g', 'newgridnewgridnewgrid1']);
  });

  it('stops at the limit and shows why', async () => {
    const practiceGrids = vi.fn().mockResolvedValue({ grids, maxGrids: 2, lifetimeHours: 24, enabled: true });
    TestBed.configureTestingModule({
      providers: [provideRouter([]), { provide: ApiService, useValue: { practiceGrids } }],
    });
    const fixture = TestBed.createComponent(PracticePage);
    await settle(fixture);
    const el = fixture.nativeElement as HTMLElement;

    expect(button(el, 'New practice grid').disabled).toBe(true);
    expect(text(el)).toContain('the most you can have at once');
  });
});

describe('GamePage picks on a practice grid', () => {
  const filled = {
    ...practiceState,
    cells: practiceState.cells.map((c) =>
      c.index === 0 ? { ...c, anime: { id: 7, title: 'Cowboy Bebop' }, score: 40, tier: 'Common' } : c,
    ),
  };

  it('opens a filled cell to replace or remove its pick', async () => {
    const getGrid = vi.fn().mockResolvedValue(filled);
    const clearCell = vi.fn().mockResolvedValue(practiceState);
    TestBed.configureTestingModule({
      providers: [provideRouter([]), { provide: ApiService, useValue: { getGrid, clearCell, search: vi.fn() } }],
    });
    const fixture = TestBed.createComponent(GamePage);
    fixture.componentRef.setInput('id', 'abcdefghijklmnopqrstuv');
    await settle(fixture);
    const el = fixture.nativeElement as HTMLElement;

    (el.querySelector('button[aria-label="Change or remove Cowboy Bebop"]') as HTMLButtonElement).click();
    await settle(fixture);
    expect(text(el.querySelector('.current')!)).toContain('Your pick: Cowboy Bebop');

    button(el, 'Remove pick').click();
    await settle(fixture);
    expect(clearCell).toHaveBeenCalledWith(0, 'abcdefghijklmnopqrstuv');
    expect(el.querySelector('app-picker')).toBeNull();
    expect(el.querySelector('button[aria-label="Change or remove Cowboy Bebop"]')).toBeNull();
  });

  it('keeps picks final after giving up', async () => {
    const getGrid = vi.fn().mockResolvedValue({ ...filled, gaveUp: true, isFinished: true });
    const reveal = vi.fn().mockResolvedValue({ cells: [] });
    TestBed.configureTestingModule({
      providers: [provideRouter([]), { provide: ApiService, useValue: { getGrid, reveal } }],
    });
    const fixture = TestBed.createComponent(GamePage);
    fixture.componentRef.setInput('id', 'abcdefghijklmnopqrstuv');
    await settle(fixture);
    expect((fixture.nativeElement as HTMLElement).querySelector('button.editable')).toBeNull();
  });
});
