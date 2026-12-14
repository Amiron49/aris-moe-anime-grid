import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { ApiService } from './core/api.service';
import { AdminNerfs } from './admin/admin-nerfs';
import { VotesPage } from './votes/votes-page';

const wait = (ms: number) => new Promise((resolve) => setTimeout(resolve, ms));
const text = (el: Element) => el.textContent?.replace(/\s+/g, ' ') ?? '';

async function settle(fixture: { whenStable(): Promise<unknown>; detectChanges(): void }) {
  await wait(0);
  await fixture.whenStable();
  fixture.detectChanges();
}

const matchCounts = {
  total: 812,
  tops: [
    { top: 1000, matches: 40 },
    { top: 500, matches: 22 },
    { top: 250, matches: 9 },
    { top: 100, matches: 3 },
  ],
};

const openVote = {
  id: 'v1',
  identity: 'Tag:action drama',
  label: 'Tag: Action Drama',
  description: "Tagged 'action drama' on anime databases.",
  isOpen: true,
  totalVotes: 4,
  counts: null,
  myVote: null,
  matchCounts,
};

const closedVote = {
  ...openVote,
  id: 'v0',
  isOpen: false,
  closedAt: new Date('2026-12-10T12:00:00Z'),
  result: 'Less50',
  resultPercentLess: 50,
  myVote: 'Ban',
  counts: [
    { level: 'ChangeNothing', votes: 1 },
    { level: 'Less50', votes: 2 },
    { level: 'Ban', votes: 1 },
  ],
};

describe('VotesPage', () => {
  it('shows the clue with its match counts, hides open tallies, and casts a vote', async () => {
    const votes = vi.fn().mockResolvedValue({ open: [openVote], closed: [closedVote], canVote: true });
    const castVote = vi.fn().mockResolvedValue(undefined);
    TestBed.configureTestingModule({ providers: [provideRouter([]), { provide: ApiService, useValue: { votes, castVote } }] });
    const fixture = TestBed.createComponent(VotesPage);
    await settle(fixture);
    const el = fixture.nativeElement as HTMLElement;

    expect(text(el)).toContain('Tag: Action Drama');
    expect(text(el)).toContain('812 matching anime. 40 in the top 1000, 22 in the top 500, 9 in the top 250, 3 in the top 100 rated.');
    expect(text(el)).toContain('4 votes so far');
    expect(text(el)).toContain('Tag: Action Drama: 50% less likely');
    expect(text(el)).toContain('You voted "Ban it"');
    // Only the closed vote has a tally.
    expect(el.querySelectorAll('.tally').length).toBe(1);

    const radios = el.querySelectorAll<HTMLInputElement>('input[type="radio"]');
    expect(radios.length).toBe(6);
    radios[5].click();
    await settle(fixture);
    expect(castVote).toHaveBeenCalledWith('v1', 'Ban');
  });

  it('asks guests to sign in and disables voting', async () => {
    const votes = vi.fn().mockResolvedValue({ open: [openVote], closed: [], canVote: false });
    TestBed.configureTestingModule({ providers: [provideRouter([]), { provide: ApiService, useValue: { votes } }] });
    const fixture = TestBed.createComponent(VotesPage);
    await settle(fixture);
    const el = fixture.nativeElement as HTMLElement;

    expect(text(el)).toContain('Sign in with an account to vote');
    expect(el.querySelector('fieldset')!.disabled).toBe(true);
  });
});

describe('AdminNerfs', () => {
  it('shows turnout instead of the tally, and reveals it on request', async () => {
    const running = { ...openVote, turnout: { activeAccounts: 20, voted: 5, percent: 25 } };
    const adminVotes = vi
      .fn()
      .mockImplementation((reveal: boolean) =>
        Promise.resolve([reveal ? { ...running, counts: [{ level: 'Ban', votes: 5 }] } : running]),
      );
    const adminNerfs = vi.fn().mockResolvedValue([
      { id: 'n1', identity: 'Tag:isekai', label: 'Tag: Isekai', percentLess: 75, voteId: 'v0', isCandidate: true },
    ]);
    TestBed.configureTestingModule({
      providers: [provideRouter([]), { provide: ApiService, useValue: { adminVotes, adminNerfs } }],
    });
    const fixture = TestBed.createComponent(AdminNerfs);
    await settle(fixture);
    const el = fixture.nativeElement as HTMLElement;

    expect(text(el)).toContain('Turnout 25%: 5 of 20 active accounts');
    expect(el.querySelector('.tally')).toBeNull();
    expect(text(el)).toContain('Tag: Isekai');

    await fixture.componentInstance.toggleReveal(true);
    await settle(fixture);
    expect(adminVotes).toHaveBeenLastCalledWith(true);
    expect(text(el.querySelector('.tally')!)).toContain('Ban it: 5');
  });
});

describe('AdminDiscord', () => {
  it('lists servers with their settings, flags a missing channel, and sends a failed post again', async () => {
    const overview = {
      enabled: true,
      linkedUsers: 3,
      servers: [
        { guildId: '1', name: 'Anime Club', channelId: null, announceEnabled: true, announceVotes: true, resultsEnabled: true,
          autopostPlayers: 2, sent: 4, pending: 0, failed: 1 },
      ],
      posts: [{ id: 'p1', kind: 'VoteOpened', guildId: '1', guildName: 'Anime Club', attempts: 1, errorEscaped: 'Channel not reachable (403).' }],
    };
    const adminDiscord = vi.fn().mockResolvedValue(overview);
    const retryDiscordPost = vi.fn().mockResolvedValue(undefined);
    TestBed.configureTestingModule({
      providers: [provideRouter([]), { provide: ApiService, useValue: { adminDiscord, retryDiscordPost } }],
    });
    const { AdminDiscord } = await import('./admin/admin-discord');
    const fixture = TestBed.createComponent(AdminDiscord);
    await settle(fixture);
    const el = fixture.nativeElement as HTMLElement;

    expect(text(el)).toContain('Anime Club');
    expect(text(el)).toContain('No channel');
    expect(text(el)).toContain('Failed: Channel not reachable (403).');

    [...el.querySelectorAll('button')].find((b) => b.textContent?.includes('Send again'))!.click();
    await settle(fixture);
    expect(retryDiscordPost).toHaveBeenCalledWith('p1');

    fixture.componentInstance.query = 'club';
    await fixture.componentInstance.load();
    expect(adminDiscord).toHaveBeenLastCalledWith('club', false);
  });
});
