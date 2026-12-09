import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { DateOnly } from '@microsoft/kiota-abstractions';
import { ArchivePage } from './archive/archive-page';
import { ApiService } from './core/api.service';
import { PrivacyPage } from './privacy/privacy-page';
import { AboutPage } from './about/about-page';
import { ImprintPage } from './imprint/imprint-page';
import { TermsPage } from './terms/terms-page';
import { DiscordPage } from './discord/discord-page';
import { StatsPage } from './stats/stats-page';

const day = (d: number) => new DateOnly({ year: 2026, month: 12, day: d });

describe('ArchivePage', () => {
  it('lists each day with the player status and links old days by date', async () => {
    const archive = vi.fn().mockResolvedValue({
      from: day(1),
      to: day(8),
      entries: [
        { date: day(8), status: 'NotStarted', maxScore: 900 },
        { date: day(7), status: 'Finished', score: 412, maxScore: 900, gaveUp: true },
        { date: day(6), status: 'InProgress', score: 120, maxScore: 900 },
      ],
    });
    TestBed.configureTestingModule({ providers: [provideRouter([]), { provide: ApiService, useValue: { archive } }] });
    const fixture = TestBed.createComponent(ArchivePage);
    await fixture.whenStable();

    const items = [...fixture.nativeElement.querySelectorAll('li')] as HTMLElement[];
    const text = (i: HTMLElement) => [...i.querySelectorAll('span')].map((s) => s.textContent?.trim()).join(' | ');
    expect(items.map(text)).toEqual([
      '2026-12-08 (today) | Not played',
      '2026-12-07 | 412 / 900 (gave up)',
      '2026-12-06 | In progress · 120 so far',
    ]);
    expect(items[1].querySelector('a')?.getAttribute('href')).toBe('/?date=2026-12-07');
    expect(items[0].querySelector('a')?.getAttribute('href')).toBe('/');
  });
});

describe('StatsPage', () => {
  it('shows streaks and tier counts', async () => {
    const stats = vi.fn().mockResolvedValue({
      played: 3, finished: 2, completionRate: 0.667, averageScore: 215, bestScore: 280, averageGuesses: 10,
      currentStreak: 2, bestStreak: 5, tierCounts: { common: 1, uncommon: 2, rare: 3, veryRare: 4 },
    });
    TestBed.configureTestingModule({ providers: [provideRouter([]), { provide: ApiService, useValue: { stats } }] });
    const fixture = TestBed.createComponent(StatsPage);
    await fixture.whenStable();

    const el = fixture.nativeElement as HTMLElement;
    const pairs = [...el.querySelectorAll('dl div, table tr')].map((row) =>
      [...row.children].map((c) => c.textContent?.trim()).join(': '),
    );
    expect(pairs).toContain('Current streak: 2');
    expect(pairs).toContain('Best streak: 5');
    expect(pairs).toContain('💎 Very rare: 4');
  });
});

describe('PrivacyPage', () => {
  it('deletes the data only after a confirm', async () => {
    const deleteMe = vi.fn().mockResolvedValue(undefined);
    TestBed.configureTestingModule({ providers: [provideRouter([]), { provide: ApiService, useValue: { deleteMe } }] });
    const fixture = TestBed.createComponent(PrivacyPage);
    await fixture.whenStable();
    const el = fixture.nativeElement as HTMLElement;
    const button = (name: string) => [...el.querySelectorAll('button')].find((b) => b.textContent?.includes(name))!;

    button('Delete all my data').click();
    await fixture.whenStable();
    expect(deleteMe).not.toHaveBeenCalled();

    button('Yes, delete everything').click();
    await fixture.whenStable();
    expect(deleteMe).toHaveBeenCalledTimes(1);
    expect(el.textContent).toContain('Your data has been deleted');
    expect(el.querySelector('a[download]')?.getAttribute('href')).toBe('/players/me/export');
  });
});

describe('AboutPage', () => {
  it('owns up to who made the site and credits the data sources', async () => {
    TestBed.configureTestingModule({ providers: [provideRouter([])] });
    const fixture = TestBed.createComponent(AboutPage);
    await fixture.whenStable();
    const el = fixture.nativeElement as HTMLElement;
    expect(el.textContent).toContain('this site is AI slop');
    const links = [...el.querySelectorAll('a')].map((a) => a.getAttribute('href'));
    expect(links).toContain('https://github.com/cedya77/anime-offline-database');
    expect(links).toContain('https://github.com/manami-project/anime-offline-database');
    expect(links).toContain('https://anilist.co');
    expect(links).toContain('https://github.com/Amiron49/aris-moe-anime-grid');
  });
});

describe('ImprintPage', () => {
  it('names who runs the site and links the privacy policy', async () => {
    TestBed.configureTestingModule({ providers: [provideRouter([])] });
    const fixture = TestBed.createComponent(ImprintPage);
    await fixture.whenStable();
    const el = fixture.nativeElement as HTMLElement;
    expect(el.textContent).toContain('Angaben gemäß § 5 DDG');
    expect(el.textContent).toContain('90478 Nürnberg');
    expect(el.querySelector('a')?.getAttribute('href')).toBe('/privacy');
  });
});

describe('TermsPage', () => {
  it('covers the bot and links the imprint and privacy policy', async () => {
    TestBed.configureTestingModule({ providers: [provideRouter([])] });
    const fixture = TestBed.createComponent(TermsPage);
    await fixture.whenStable();
    const el = fixture.nativeElement as HTMLElement;
    expect(el.textContent).toContain('Discord bot');
    expect(el.textContent).toContain('German law applies');
    const links = Array.from(el.querySelectorAll('a')).map((a) => a.getAttribute('href'));
    expect(links).toContain('/imprint');
    expect(links).toContain('/privacy');
  });
});

describe('DiscordPage', () => {
  it('explains the commands and offers the invite link when the bot is on', async () => {
    const invite = 'https://discord.com/oauth2/authorize?client_id=42&scope=bot+applications.commands&permissions=52224';
    const discordStatus = vi.fn().mockResolvedValue({ enabled: true, username: null, autopostServers: 0, inviteUrl: invite });
    TestBed.configureTestingModule({ providers: [provideRouter([]), { provide: ApiService, useValue: { discordStatus } }] });
    const fixture = TestBed.createComponent(DiscordPage);
    await fixture.whenStable();
    fixture.detectChanges();

    const el = fixture.nativeElement as HTMLElement;
    expect(el.textContent).toContain('/animegrid link');
    expect(el.textContent).toContain('/animegrid-autopost state:on');
    expect(el.textContent).toContain('/animegrid results state:off');
    expect(el.querySelector<HTMLAnchorElement>('a.button')?.href).toBe(invite);
  });

  it('still explains the commands when the bot is off', async () => {
    const discordStatus = vi.fn().mockResolvedValue({ enabled: false, username: null, autopostServers: 0 });
    TestBed.configureTestingModule({ providers: [provideRouter([]), { provide: ApiService, useValue: { discordStatus } }] });
    const fixture = TestBed.createComponent(DiscordPage);
    await fixture.whenStable();
    fixture.detectChanges();

    const el = fixture.nativeElement as HTMLElement;
    expect(el.querySelector('a.button')).toBeNull();
    expect(el.textContent).toContain("isn't available");
    expect(el.textContent).toContain('/animegrid result');
  });
});
