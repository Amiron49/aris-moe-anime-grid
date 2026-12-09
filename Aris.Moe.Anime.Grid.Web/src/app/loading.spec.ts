import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { DateOnly } from '@microsoft/kiota-abstractions';
import { AccountPage } from './account/account-page';
import { ArchivePage } from './archive/archive-page';
import { AccountStore } from './core/account.store';
import { ApiService } from './core/api.service';
import { GamePage } from './grid/game-page';
import { LeaderboardPage } from './leaderboard/leaderboard-page';
import { PickerComponent, searchDebounceMs } from './picker/picker';
import { StatsPage } from './stats/stats-page';

const day = (d: number) => new DateOnly({ year: 2026, month: 12, day: d });
const wait = (ms: number) => new Promise((resolve) => setTimeout(resolve, ms));

/** Lets the answered request's async chain finish, then renders. */
async function settle(fixture: { whenStable(): Promise<unknown> }) {
  await wait(0);
  await fixture.whenStable();
}

/** A promise the test resolves when it wants the "server" to answer. */
function deferred<T>() {
  let resolve!: (value: T) => void;
  const promise = new Promise<T>((r) => (resolve = r));
  return { promise, resolve };
}

/** The stand-in content of a page: present, busy, announced, and impossible to click or focus. */
function expectSkeleton(el: HTMLElement, label: string): HTMLElement {
  const region = el.querySelector('app-skeleton-region') as HTMLElement;
  expect(region).not.toBeNull();
  expect(region.getAttribute('aria-busy')).toBe('true');
  expect(region.querySelector('[role=status]')?.textContent).toBe(label);
  const dummy = region.querySelector('.dummy') as HTMLElement;
  expect(dummy.hasAttribute('inert')).toBe(true);
  expect(dummy.getAttribute('aria-hidden')).toBe('true');
  return dummy;
}

describe('Loading states', () => {
  it('draws an empty 3×3 grid while the puzzle loads, then the real one', async () => {
    const grid = deferred<unknown>();
    const getGrid = vi.fn().mockReturnValue(grid.promise);
    TestBed.configureTestingModule({ providers: [provideRouter([]), { provide: ApiService, useValue: { getGrid } }] });
    const fixture = TestBed.createComponent(GamePage);
    await fixture.whenStable();
    const el = fixture.nativeElement as HTMLElement;

    const dummy = expectSkeleton(el, 'Loading the grid…');
    expect(dummy.querySelectorAll('thead th').length).toBe(4);
    expect(dummy.querySelectorAll('tbody tr').length).toBe(3);
    expect(dummy.querySelectorAll('td .skeleton').length).toBe(9);
    expect(dummy.querySelector('app-cell')).toBeNull();
    expect((dummy.querySelector('.actions button') as HTMLButtonElement).disabled).toBe(true);

    grid.resolve({
      date: day(9), today: day(9), size: 3, guessCount: 0, isFinished: false,
      columns: [{ label: 'A' }, { label: 'B' }, { label: 'C' }],
      rows: [{ label: 'D' }, { label: 'E' }, { label: 'F' }],
      cells: Array.from({ length: 9 }, (_, index) => ({ index })),
    });
    await settle(fixture);
    expect(el.querySelector('app-skeleton-region')).toBeNull();
    expect(el.querySelectorAll('app-cell').length).toBe(9);
  });

  it('shows the stat names with placeholder numbers until the stats are in', async () => {
    const stats = deferred<unknown>();
    TestBed.configureTestingModule({
      providers: [provideRouter([]), { provide: ApiService, useValue: { stats: () => stats.promise } }],
    });
    const fixture = TestBed.createComponent(StatsPage);
    await fixture.whenStable();
    const el = fixture.nativeElement as HTMLElement;

    const dummy = expectSkeleton(el, 'Loading your stats…');
    const names = [...dummy.querySelectorAll('dt')].map((dt) => dt.textContent);
    expect(names).toContain('Current streak');
    expect(dummy.querySelectorAll('dd .skeleton').length).toBe(names.length);
    expect(dummy.querySelectorAll('table.tiers tr').length).toBe(4);

    stats.resolve({ played: 1, completionRate: 1, currentStreak: 1, bestStreak: 1, tierCounts: {} });
    await settle(fixture);
    expect(el.querySelector('app-skeleton-region')).toBeNull();
  });

  it('draws leaderboard rows and keeps the period tabs still while a board loads', async () => {
    const board = deferred<unknown>();
    const leaderboard = vi.fn().mockReturnValue(board.promise);
    const account = vi.fn().mockResolvedValue({ signedIn: false });
    TestBed.configureTestingModule({
      providers: [provideRouter([]), { provide: ApiService, useValue: { leaderboard, account } }],
    });
    const fixture = TestBed.createComponent(LeaderboardPage);
    await fixture.whenStable();
    const el = fixture.nativeElement as HTMLElement;

    const dummy = expectSkeleton(el, 'Loading the leaderboard…');
    expect(dummy.querySelectorAll('tbody tr').length).toBeGreaterThanOrEqual(5);
    const tabs = [...el.querySelectorAll('[role=tab]')] as HTMLButtonElement[];
    expect(tabs.every((t) => t.disabled)).toBe(true);
    tabs[1].click();
    expect(leaderboard).toHaveBeenCalledTimes(1);

    board.resolve({ from: day(9), to: day(9), totalPlayers: 0, lines: [] });
    await settle(fixture);
    expect(el.querySelector('app-skeleton-region')).toBeNull();
    expect(tabs.some((t) => t.disabled)).toBe(false);
  });

  it('lists placeholder days while the archive loads', async () => {
    TestBed.configureTestingModule({
      providers: [provideRouter([]), { provide: ApiService, useValue: { archive: () => new Promise(() => {}) } }],
    });
    const fixture = TestBed.createComponent(ArchivePage);
    await fixture.whenStable();
    const dummy = expectSkeleton(fixture.nativeElement, 'Loading the archive…');
    expect(dummy.querySelectorAll('li').length).toBeGreaterThanOrEqual(5);
    expect(dummy.querySelector('a[href]')).toBeNull();
  });

  it('draws the account page with disabled controls until the account is known', async () => {
    const account = deferred<unknown>();
    TestBed.configureTestingModule({
      providers: [provideRouter([]), { provide: ApiService, useValue: { account: () => account.promise } }],
    });
    const fixture = TestBed.createComponent(AccountPage);
    await fixture.whenStable();
    const el = fixture.nativeElement as HTMLElement;

    const dummy = expectSkeleton(el, 'Loading your account…');
    const controls = [...dummy.querySelectorAll('input, button')] as (HTMLInputElement | HTMLButtonElement)[];
    expect(controls.length).toBeGreaterThan(0);
    expect(controls.every((c) => c.disabled)).toBe(true);

    account.resolve({ signedIn: true, displayName: 'Aris', passkeys: [], logins: [], providers: [] });
    await settle(fixture);
    expect(el.querySelector('app-skeleton-region')).toBeNull();
    expect((el.querySelector('#display-name') as HTMLInputElement).disabled).toBe(false);
  });

  it('keeps an account the header already had, but locked, until the page has reloaded it', async () => {
    const account = deferred<unknown>();
    TestBed.configureTestingModule({
      providers: [provideRouter([]), { provide: ApiService, useValue: { account: () => account.promise } }],
    });
    const cached = { signedIn: true, displayName: 'Aris', passkeys: [], logins: [], providers: [] };
    TestBed.inject(AccountStore).set(cached);
    const fixture = TestBed.createComponent(AccountPage);
    await fixture.whenStable();
    const el = fixture.nativeElement as HTMLElement;

    const content = el.querySelector('[aria-busy=true]') as HTMLElement;
    expect(content.classList).toContain('is-loading');
    expect(content.hasAttribute('inert')).toBe(true);
    expect((el.querySelector('#display-name') as HTMLInputElement).disabled).toBe(true);
    const buttons = [...el.querySelectorAll('button')] as HTMLButtonElement[];
    expect(buttons.every((b) => b.disabled)).toBe(true);

    account.resolve(cached);
    await settle(fixture);
    expect(el.querySelector('.is-loading')).toBeNull();
    expect((el.querySelector('#display-name') as HTMLInputElement).disabled).toBe(false);
  });

  it('shows placeholder results while a search runs, and Enter waits for real ones', async () => {
    const results = deferred<unknown>();
    TestBed.configureTestingModule({ providers: [{ provide: ApiService, useValue: { search: () => results.promise } }] });
    const fixture = TestBed.createComponent(PickerComponent);
    fixture.componentRef.setInput('column', { label: 'A' });
    fixture.componentRef.setInput('row', { label: 'B' });
    const picked: unknown[] = [];
    fixture.componentInstance.picked.subscribe((a) => picked.push(a));
    await fixture.whenStable();
    const el = fixture.nativeElement as HTMLElement;
    const input = el.querySelector('input') as HTMLInputElement;

    input.value = 'cowboy';
    input.dispatchEvent(new Event('input'));
    await wait(searchDebounceMs + 30);
    await fixture.whenStable();
    expect(el.querySelector('ul')?.getAttribute('aria-busy')).toBe('true');
    const dummies = el.querySelectorAll('li.dummy');
    expect(dummies.length).toBe(5);
    expect(dummies[0].hasAttribute('inert')).toBe(true);
    input.dispatchEvent(new KeyboardEvent('keydown', { key: 'Enter' }));
    expect(picked).toEqual([]);

    results.resolve([{ id: 1, title: 'Cowboy Bebop' }]);
    await settle(fixture);
    expect(el.querySelector('li.dummy')).toBeNull();
    expect(el.querySelectorAll('li[role=option]').length).toBe(1);
  });
});
