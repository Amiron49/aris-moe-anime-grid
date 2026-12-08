import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { DateOnly } from '@microsoft/kiota-abstractions';
import { AdminPage } from './admin/admin-page';
import { AdminPlayers } from './admin/admin-players';
import { AdminPuzzles, addDays } from './admin/admin-puzzles';
import { AccountStore } from './core/account.store';
import { ApiService } from './core/api.service';

const date = (s: string) => DateOnly.parse(s)!;
const text = (el: Element) => el.textContent?.replace(/\s+/g, ' ') ?? '';
const button = (el: HTMLElement, label: string) =>
  [...el.querySelectorAll('button')].find((b) => b.textContent?.trim() === label)!;

describe('AdminPage', () => {
  it('lets a signed-in account claim admin with the key', async () => {
    const account = vi.fn().mockResolvedValue({ signedIn: true, displayName: 'Mir', isAdmin: false });
    const claimAdmin = vi.fn().mockResolvedValue({ signedIn: true, displayName: 'Mir', isAdmin: true });
    TestBed.configureTestingModule({
      providers: [provideRouter([]), { provide: ApiService, useValue: { account, claimAdmin } }],
    });
    await TestBed.inject(AccountStore).refresh();
    const fixture = TestBed.createComponent(AdminPage);
    await fixture.whenStable();
    const el = fixture.nativeElement as HTMLElement;
    expect(text(el)).toContain("which isn't an admin");

    const input = el.querySelector('input')!;
    input.value = 'secret';
    input.dispatchEvent(new Event('input'));
    await fixture.whenStable();
    button(el, 'Make me an admin').click();
    await fixture.whenStable();

    expect(claimAdmin).toHaveBeenCalledWith('secret');
    expect(text(el)).toContain('Overview');
    expect(text(el)).toContain('Players');
  });

  it('asks guests to sign in first', async () => {
    const account = vi.fn().mockResolvedValue({ signedIn: false, isAdmin: false });
    TestBed.configureTestingModule({ providers: [provideRouter([]), { provide: ApiService, useValue: { account } }] });
    await TestBed.inject(AccountStore).refresh();
    const fixture = TestBed.createComponent(AdminPage);
    await fixture.whenStable();
    expect(text(fixture.nativeElement)).toContain('Sign in first');
  });
});

describe('AdminPlayers', () => {
  const players = [
    { id: 'a', displayName: 'Mir', hasAccount: true, isAdmin: true, isMe: true, passkeys: 1, logins: [], gridsPlayed: 3, gridsFinished: 2,
      createdAt: new Date('2026-12-01'), lastSeenAt: new Date('2026-12-08') },
    { id: 'b', displayName: 'Ren', hasAccount: true, isAdmin: false, isMe: false, passkeys: 0, logins: ['AniList'], gridsPlayed: 1, gridsFinished: 1,
      discordUsername: 'ren', createdAt: new Date('2026-12-02'), lastSeenAt: new Date('2026-12-07') },
  ];

  it('lists players and promotes one', async () => {
    const adminPlayers = vi.fn().mockResolvedValue({ total: 2, page: 1, pageSize: 25, players });
    const setAdmin = vi.fn().mockResolvedValue({ ...players[1], isAdmin: true });
    TestBed.configureTestingModule({
      providers: [provideRouter([]), { provide: ApiService, useValue: { adminPlayers, setAdmin } }],
    });
    const fixture = TestBed.createComponent(AdminPlayers);
    await fixture.whenStable();
    const el = fixture.nativeElement as HTMLElement;

    const rows = [...el.querySelectorAll('tbody tr')].map(text);
    const tags = [...el.querySelectorAll('tbody tr')][0].querySelectorAll('.tag');
    expect([...tags].map((t) => t.textContent)).toEqual(['admin', 'you']);
    expect(rows[0]).not.toContain('Make admin');
    expect(rows[1]).toContain('AniList, Discord: ren');
    expect(adminPlayers).toHaveBeenCalledWith('', 'Accounts', 1, 25);

    button(el, 'Make admin').click();
    await fixture.whenStable();
    expect(setAdmin).toHaveBeenCalledWith('b', true);
    expect(el.querySelector('[role=status]')?.textContent).toContain('Ren is now an admin.');
  });

  it('asks before deleting', async () => {
    const adminPlayers = vi.fn().mockResolvedValue({ total: 2, page: 1, pageSize: 25, players });
    const deletePlayer = vi.fn().mockResolvedValue(undefined);
    TestBed.configureTestingModule({
      providers: [provideRouter([]), { provide: ApiService, useValue: { adminPlayers, deletePlayer } }],
    });
    const fixture = TestBed.createComponent(AdminPlayers);
    await fixture.whenStable();
    const el = fixture.nativeElement as HTMLElement;

    button(el, 'Delete').click();
    await fixture.whenStable();
    expect(deletePlayer).not.toHaveBeenCalled();
    button(el, 'Delete everything').click();
    await fixture.whenStable();
    expect(deletePlayer).toHaveBeenCalledWith('b');
  });
});

describe('AdminPuzzles', () => {
  it('shows two weeks with grids, match counts and a generate button for empty future days', async () => {
    const adminStats = vi.fn().mockResolvedValue({ today: date('2026-12-08') });
    const puzzle = {
      date: date('2026-12-08'),
      gridId: 'g',
      hasBeenPlayed: true,
      columns: [{ label: 'Studio: MAPPA' }, { label: 'Tag: Isekai' }],
      rows: [{ label: 'Movie' }, { label: 'Aired in 2010s' }],
      cells: [0, 1, 2, 3].map((index) => ({ index, possibleMatches: index * 10 + 5 })),
      stats: { players: 4, finished: 3, gaveUp: 1, averageScore: 210.5 },
    };
    const adminPuzzles = vi.fn().mockResolvedValue([puzzle]);
    const generatePuzzle = vi.fn().mockResolvedValue(puzzle);
    TestBed.configureTestingModule({
      providers: [provideRouter([]), { provide: ApiService, useValue: { adminStats, adminPuzzles, generatePuzzle } }],
    });
    const fixture = TestBed.createComponent(AdminPuzzles);
    await fixture.whenStable();
    const el = fixture.nativeElement as HTMLElement;

    expect(adminPuzzles).toHaveBeenCalledWith('2026-12-05', '2026-12-18');
    const articles = el.querySelectorAll('article');
    expect(articles.length).toBe(14);
    const today = text(articles[3] as HTMLElement);
    expect(today).toContain('4 played · 3 finished · 1 gave up · avg score 210.5');
    expect([...articles[3].querySelectorAll('td')].map((td) => td.textContent?.trim())).toEqual(['5', '15', '25', '35']);
    expect(today).toContain("Already played, so it can't be replaced.");
    // Past empty days have nothing to generate; future ones do.
    expect(articles[0].querySelector('button')).toBeNull();
    (articles[4].querySelector('button') as HTMLButtonElement).click();
    await fixture.whenStable();
    expect(generatePuzzle).toHaveBeenCalledWith('2026-12-09');
  });

  it('adds days across month ends', () => {
    expect(addDays('2026-12-30', 3)).toBe('2027-01-02');
    expect(addDays('2026-03-01', -1)).toBe('2026-02-28');
  });
});
