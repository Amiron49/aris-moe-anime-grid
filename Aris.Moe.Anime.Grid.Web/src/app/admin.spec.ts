import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { DateOnly } from '@microsoft/kiota-abstractions';
import { AdminAnime } from './admin/admin-anime';
import { AdminCustomGrids } from './admin/admin-custom-grids';
import { AdminPage } from './admin/admin-page';
import { AdminPlayers } from './admin/admin-players';
import { AdminPuzzles, addDays } from './admin/admin-puzzles';
import { AdminScoreRecalculation } from './admin/admin-score-recalculation';
import { AdminServer, METRICS_SOURCE, MetricsSource, ServerSample, bytes } from './admin/admin-server';
import { niceCeiling } from './admin/metric-chart';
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
    const launchCutoff = vi.fn().mockResolvedValue(null);
    TestBed.configureTestingModule({
      providers: [
        provideRouter([]),
        { provide: ApiService, useValue: { adminStats, adminPuzzles, generatePuzzle, launchCutoff } },
      ],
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
    expect(today).toContain('Already played; replacing voids those plays.');
    expect(text(el)).toContain('No cutoff: every day is visible.');
    // Past empty days have nothing to generate; future ones do.
    expect(articles[0].querySelector('button')).toBeNull();
    (articles[4].querySelector('button') as HTMLButtonElement).click();
    await fixture.whenStable();
    expect(generatePuzzle).toHaveBeenCalledWith('2026-12-09', { mode: 'Normal', minMatches: undefined });
  });

  const playedPuzzle = {
    date: date('2026-12-08'),
    gridId: 'g',
    hasBeenPlayed: true,
    columns: [{ label: 'Movie' }],
    rows: [{ label: 'TV' }],
    cells: [{ index: 0, possibleMatches: 50 }],
    stats: { players: 4, finished: 3, gaveUp: 1, averageScore: 210.5 },
  };

  it('force-replaces a played grid only after confirming how many plays it voids', async () => {
    const adminStats = vi.fn().mockResolvedValue({ today: date('2026-12-08') });
    const adminPuzzles = vi.fn().mockResolvedValue([playedPuzzle]);
    const replacePuzzle = vi.fn().mockResolvedValue({ ...playedPuzzle, hasBeenPlayed: false });
    const launchCutoff = vi.fn().mockResolvedValue(null);
    TestBed.configureTestingModule({
      providers: [
        provideRouter([]),
        { provide: ApiService, useValue: { adminStats, adminPuzzles, replacePuzzle, launchCutoff } },
      ],
    });
    const fixture = TestBed.createComponent(AdminPuzzles);
    await fixture.whenStable();
    const el = fixture.nativeElement as HTMLElement;

    button(el, 'Replace anyway…').click();
    await fixture.whenStable();
    expect(replacePuzzle).not.toHaveBeenCalled();
    const today = text(el.querySelectorAll('article')[3] as HTMLElement);
    expect(today).toContain('4 players have played this grid (3 finished).');
    expect(today).toContain('voids those plays');

    button(el, 'Void 4 plays and replace').click();
    await fixture.whenStable();
    expect(replacePuzzle).toHaveBeenCalledWith('2026-12-08', true, { mode: 'Normal', minMatches: undefined });
    expect(text(el)).toContain('Replaced the grid for 2026-12-08 and voided its plays.');
  });

  it('edits the launch cutoff and marks earlier days as hidden', async () => {
    const adminStats = vi.fn().mockResolvedValue({ today: date('2026-12-08') });
    const adminPuzzles = vi.fn().mockResolvedValue([playedPuzzle]);
    const launchCutoff = vi.fn().mockResolvedValue('2026-12-07');
    const setLaunchCutoff = vi.fn().mockImplementation(async (d: string | null) => d);
    TestBed.configureTestingModule({
      providers: [
        provideRouter([]),
        { provide: ApiService, useValue: { adminStats, adminPuzzles, launchCutoff, setLaunchCutoff } },
      ],
    });
    const fixture = TestBed.createComponent(AdminPuzzles);
    await fixture.whenStable();
    const el = fixture.nativeElement as HTMLElement;

    const articles = el.querySelectorAll('article');
    // The window starts on 2026-12-05; the 5th and 6th are before the cutoff, the 7th is the cutoff day.
    expect([...articles].map((a) => a.classList.contains('hidden'))).toEqual([
      true, true, false, false, false, false, false, false, false, false, false, false, false, false,
    ]);
    expect(text(articles[0] as HTMLElement)).toContain('hidden from players');
    expect((el.querySelector('input[type=date]') as HTMLInputElement).value).toBe('2026-12-07');

    const input = el.querySelector('input[type=date]') as HTMLInputElement;
    input.value = '2026-12-10';
    button(el, 'Save').click();
    await fixture.whenStable();
    expect(setLaunchCutoff).toHaveBeenCalledWith('2026-12-10');
    expect(text(el)).toContain("The cutoff is after today, so players can't play today's grid.");
    expect(el.querySelectorAll('article.hidden').length).toBe(5);

    button(el, 'Show every day').click();
    await fixture.whenStable();
    expect(setLaunchCutoff).toHaveBeenLastCalledWith(null);
    expect(el.querySelectorAll('article.hidden').length).toBe(0);
  });

  it('generates the hardest grid with a custom minimum and shows its difficulty', async () => {
    const adminStats = vi.fn().mockResolvedValue({ today: date('2026-12-08') });
    const hardPuzzle = { ...playedPuzzle, date: date('2026-12-09'), hasBeenPlayed: false, difficulty: 71,
      cells: [{ index: 0, possibleMatches: 20, difficulty: 74 }] };
    const adminPuzzles = vi.fn().mockResolvedValueOnce([playedPuzzle]).mockResolvedValue([playedPuzzle, hardPuzzle]);
    const generatePuzzle = vi.fn().mockResolvedValue(hardPuzzle);
    const launchCutoff = vi.fn().mockResolvedValue(null);
    TestBed.configureTestingModule({
      providers: [
        provideRouter([]),
        { provide: ApiService, useValue: { adminStats, adminPuzzles, generatePuzzle, launchCutoff } },
      ],
    });
    const fixture = TestBed.createComponent(AdminPuzzles);
    await fixture.whenStable();
    const el = fixture.nativeElement as HTMLElement;

    const select = el.querySelector('.generation select') as HTMLSelectElement;
    select.value = 'Hardest';
    select.dispatchEvent(new Event('change'));
    const min = el.querySelector('.generation input') as HTMLInputElement;
    min.value = '20';
    min.dispatchEvent(new Event('input'));
    await fixture.whenStable();

    button(el, 'Generate hardest').click();
    await fixture.whenStable();
    expect(generatePuzzle).toHaveBeenCalledWith('2026-12-09', { mode: 'Hardest', minMatches: 20 });
    expect(text(el)).toContain('Generated the hardest grid for 2026-12-09 (difficulty 71/100).');
    const tomorrow = el.querySelectorAll('article')[4] as HTMLElement;
    expect(text(tomorrow)).toContain('difficulty 71/100');
    expect(tomorrow.querySelector('td')?.getAttribute('title')).toBe('Difficulty 74/100');
  });

  it('adds days across month ends', () => {
    expect(addDays('2026-12-30', 3)).toBe('2027-01-02');
    expect(addDays('2026-03-01', -1)).toBe('2026-02-28');
  });
});

describe('AdminServer', () => {
  const sample = (seconds: number, overrides: Partial<ServerSample> = {}): ServerSample => ({
    time: new Date(Date.UTC(2026, 11, 8, 12, 0, seconds)).toISOString(),
    cores: 4,
    uptimeSeconds: 3700 + seconds,
    processCpu: 12.5,
    processMemory: 180_000_000,
    gcHeap: 60_000_000,
    threadPoolThreads: 9,
    containerCpu: 20,
    cpuLimitCores: 2,
    containerMemory: 250_000_000,
    containerMemoryLimit: null,
    hostCpu: null,
    hostMemoryUsed: null,
    hostMemoryTotal: null,
    processReadBytesPerSecond: 0,
    processWriteBytesPerSecond: 1_500_000,
    containerReadBytesPerSecond: 0,
    containerWriteBytesPerSecond: 2_000_000,
    diskFree: 5_000_000_000,
    diskTotal: 100_000_000_000,
    databaseBytes: 42_000_000,
    walBytes: 1_200_000,
    ...overrides,
  });

  class FakeSource implements MetricsSource {
    readonly listeners = new Map<string, (event: MessageEvent<string>) => void>();
    onopen: ((event: Event) => void) | null = null;
    onerror: ((event: Event) => void) | null = null;
    readyState = 1;
    closed = false;
    addEventListener(type: string, listener: (event: MessageEvent<string>) => void): void {
      this.listeners.set(type, listener);
    }
    send(type: string, data: unknown): void {
      this.listeners.get(type)!(new MessageEvent(type, { data: JSON.stringify(data) }));
    }
    close(): void {
      this.closed = true;
    }
  }

  it('shows the history and each new sample, and closes the stream when it goes', async () => {
    const source = new FakeSource();
    TestBed.configureTestingModule({ providers: [{ provide: METRICS_SOURCE, useValue: () => source }] });
    const fixture = TestBed.createComponent(AdminServer);
    await fixture.whenStable();
    const el = fixture.nativeElement as HTMLElement;
    expect(text(el)).toContain('Connecting');

    source.send('history', [sample(0), sample(2)]);
    source.send('sample', sample(4, { processCpu: 33.3, processWriteBytesPerSecond: 3_400_000 }));
    await fixture.whenStable();

    expect(text(el)).toContain('Live, a new sample every 2 seconds');
    const tiles = [...el.querySelectorAll('.tiles > div')].map((d) =>
      [...d.children].map((c) => c.textContent?.trim()).join(' '),
    );
    expect(tiles).toContain('CPU, this app 33.3 % of 4 cores');
    expect(tiles).toContain('CPU, container 20.0 % of a 2 core limit');
    expect(tiles).toContain('Disk IO, this app 3.4 MB/s written, 0 B/s read');
    expect(tiles).toContain('Database 42.0 MB 1.2 MB in the WAL');
    expect(tiles).toContain('Uptime 1 h 1 min 9 pool threads');
    // Host numbers aren't there, so neither are their tiles or chart lines; the low free space is flagged.
    expect(tiles.some((t) => t.startsWith('CPU, host'))).toBe(false);
    expect(el.querySelector('.tiles .warn')?.textContent).toContain('Data volume');
    const cpuChart = el.querySelector('app-metric-chart')!;
    expect(cpuChart.querySelectorAll('path').length).toBe(2);
    expect(text(cpuChart)).toContain('This app 33.3 %');

    source.readyState = 0;
    source.onerror!(new Event('error'));
    await fixture.whenStable();
    expect(text(el)).toContain('Connection lost');

    fixture.destroy();
    expect(source.closed).toBe(true);
  });

  it('formats sizes and rounds the chart scale', () => {
    expect(bytes(999)).toBe('999 B');
    expect(bytes(1_234_567)).toBe('1.2 MB');
    expect(bytes(345_000_000)).toBe('345 MB');
    expect(niceCeiling(340)).toBe(500);
    expect(niceCeiling(0)).toBe(1);
    expect(niceCeiling(2_000_000)).toBe(2_000_000);
  });
});

describe('AdminAnime', () => {
  const detail = {
    id: 12, malId: 12, aniListId: 34, title: 'Naruto', synonyms: ['NARUTO'], format: 'TV', episodes: 220, year: 2002,
    season: 'Fall', status: 'Finished', score: 8.01, sourceCount: 6, imageUrl: null, playable: true, notPlayableReason: null,
    ratingRank: 640, titleTraits: ['OneWord'], titleFirstLetter: 'N',
    tags: [{ name: 'ninja', isClue: true, note: null }, { name: 'based on a manga', isClue: false, note: 'Excluded' }],
    studios: [{ name: 'Pierrot', isClue: true, note: null }], producers: [],
    relations: [{ id: 99, title: 'Boruto', year: 2017, format: 'TV', playable: true }],
    popularity: { loaded: true, rank: 15, listSize: 500, users: 900000, fetchedAt: new Date('2026-12-07') },
    rarity: { obscurity: 0.014, cellScore: 1, tier: 'Common', source: 'AniList top list', localEstimate: 0.1 },
    clues: [{ type: 'TitleTrait', identity: 'TitleTrait:oneword', label: 'One-word title', description: 'x', typeWeight: 1.5, playableMatches: 1234 }],
  };

  it('searches, opens a single hit, and shows its facts and clues', async () => {
    const adminAnimeSearch = vi.fn().mockResolvedValue([{ id: 12, title: 'Naruto', year: 2002, format: 'TV', playable: true }]);
    const adminAnime = vi.fn().mockResolvedValue(detail);
    TestBed.configureTestingModule({ providers: [{ provide: ApiService, useValue: { adminAnimeSearch, adminAnime } }] });
    const fixture = TestBed.createComponent(AdminAnime);
    await fixture.whenStable();
    const el = fixture.nativeElement as HTMLElement;

    const input = el.querySelector('input')!;
    input.value = 'naruto';
    input.dispatchEvent(new Event('input'));
    await fixture.whenStable();
    button(el, 'Search').click();
    await fixture.whenStable();

    expect(adminAnimeSearch).toHaveBeenCalledWith('naruto');
    expect(adminAnime).toHaveBeenCalledWith(12);
    const t = text(el);
    expect(t).toContain('Playable: can be part of a grid');
    expect(t).toContain('#15 of 500');
    expect(t).toContain('One-word title');
    expect(t).toContain('Boruto');
    expect(el.querySelector('.chip.off')?.textContent).toBe('based on a manga');
  });

  it('says why an anime is not playable', async () => {
    const adminAnime = vi.fn().mockResolvedValue({ ...detail, playable: false, notPlayableReason: "Hasn't aired yet." });
    TestBed.configureTestingModule({ providers: [{ provide: ApiService, useValue: { adminAnime } }] });
    const fixture = TestBed.createComponent(AdminAnime);
    await fixture.componentInstance.open(12);
    await fixture.whenStable();
    expect(text(fixture.nativeElement)).toContain("Not playable. Hasn't aired yet.");
  });
});

describe('AdminScoreRecalculation', () => {
  const idle = { state: 'Idle', animeTotal: 0, animeDone: 0, animeSkipped: 0, entriesChanged: 0 };

  it('starts a recalculation and shows its progress', async () => {
    const scoreRecalculation = vi.fn().mockResolvedValue(idle);
    const startScoreRecalculation = vi
      .fn()
      .mockResolvedValue({ ...idle, state: 'Running', animeTotal: 40, animeDone: 10, entriesChanged: 7 });
    TestBed.configureTestingModule({
      providers: [{ provide: ApiService, useValue: { scoreRecalculation, startScoreRecalculation } }],
    });
    const fixture = TestBed.createComponent(AdminScoreRecalculation);
    await fixture.whenStable();
    const el = fixture.nativeElement as HTMLElement;
    expect(button(el, 'Recalculate all scores').disabled).toBe(false);

    button(el, 'Recalculate all scores').click();
    await fixture.whenStable();

    expect(startScoreRecalculation).toHaveBeenCalledOnce();
    expect(text(el)).toContain('Running: 10 of 40 anime, 7 cells changed so far.');
    expect(button(el, 'Recalculate all scores').disabled).toBe(true);
    fixture.destroy();
  });

  it('shows the last run, including skipped anime and failures', async () => {
    const scoreRecalculation = vi.fn().mockResolvedValue({
      ...idle,
      state: 'Finished',
      finishedAt: new Date('2026-12-10T17:00:00Z'),
      animeTotal: 40,
      animeDone: 40,
      animeSkipped: 2,
      entriesChanged: 120,
    });
    TestBed.configureTestingModule({ providers: [{ provide: ApiService, useValue: { scoreRecalculation } }] });
    const fixture = TestBed.createComponent(AdminScoreRecalculation);
    await fixture.whenStable();

    const shown = text(fixture.nativeElement);
    expect(shown).toContain('120 cells changed across 40 anime.');
    expect(shown).toContain("2 anime were left as they were");
  });
});

describe('AdminCustomGrids', () => {
  const grid = {
    gridId: 'g1',
    link: 'abcdefghijklmnopqrstuv',
    name: 'Friday night',
    createdAt: new Date('2026-12-10T12:00:00Z'),
    columns: [{ label: 'A' }, { label: 'B' }, { label: 'C' }],
    rows: [{ label: 'D' }, { label: 'E' }, { label: 'F' }],
    cells: Array.from({ length: 9 }, (_, index) => ({ index, possibleMatches: 50 + index, difficulty: 20 })),
    stats: { players: 2, finished: 1, gaveUp: 1 },
    difficulty: 21,
  };

  it('lists custom grids with their links and makes a hardest one with a name', async () => {
    const customGrids = vi.fn().mockResolvedValueOnce([]).mockResolvedValue([grid]);
    const createCustomGrid = vi.fn().mockResolvedValue(grid);
    TestBed.configureTestingModule({
      providers: [provideRouter([]), { provide: ApiService, useValue: { customGrids, createCustomGrid } }],
    });
    const fixture = TestBed.createComponent(AdminCustomGrids);
    await fixture.whenStable();
    const el = fixture.nativeElement as HTMLElement;
    expect(text(el)).toContain('No custom grids yet.');

    const name = el.querySelector('input[type=text]') as HTMLInputElement;
    name.value = 'Friday night';
    name.dispatchEvent(new Event('input'));
    const mode = el.querySelector('select') as HTMLSelectElement;
    mode.value = 'Hardest';
    mode.dispatchEvent(new Event('change'));
    const min = el.querySelector('input[type=number]') as HTMLInputElement;
    min.value = '20';
    min.dispatchEvent(new Event('input'));
    await fixture.whenStable();
    button(el, 'Generate hardest').click();
    await fixture.whenStable();

    expect(createCustomGrid).toHaveBeenCalledWith({ mode: 'Hardest', minMatches: 20, name: 'Friday night' });
    expect(text(el.querySelector('.message')!)).toContain('https://anime-grid.aris.moe/g/abcdefghijklmnopqrstuv');
    const article = el.querySelector('article')!;
    expect(text(article)).toContain('Friday night');
    expect(text(article)).toContain('2 played · 1 finished · 1 gave up');
    expect(text(article)).toContain('difficulty 21/100');
    expect(article.querySelector('a code')?.textContent).toBe('https://anime-grid.aris.moe/g/abcdefghijklmnopqrstuv');
    expect([...article.querySelectorAll('td')].map((td) => td.textContent?.trim())[0]).toBe('50');
  });

  it('takes a grid down only after confirming', async () => {
    const customGrids = vi.fn().mockResolvedValueOnce([grid]).mockResolvedValue([]);
    const deleteCustomGrid = vi.fn().mockResolvedValue(undefined);
    TestBed.configureTestingModule({
      providers: [provideRouter([]), { provide: ApiService, useValue: { customGrids, deleteCustomGrid } }],
    });
    const fixture = TestBed.createComponent(AdminCustomGrids);
    await fixture.whenStable();
    const el = fixture.nativeElement as HTMLElement;

    button(el, 'Take down…').click();
    await fixture.whenStable();
    expect(deleteCustomGrid).not.toHaveBeenCalled();
    expect(text(el)).toContain('Existing plays are kept, still outside stats.');
    button(el, 'Yes, take it down').click();
    await fixture.whenStable();

    expect(deleteCustomGrid).toHaveBeenCalledWith('g1');
    expect(text(el)).toContain('No custom grids yet.');
  });
});
