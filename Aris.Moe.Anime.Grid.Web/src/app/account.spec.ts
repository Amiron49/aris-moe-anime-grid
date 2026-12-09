import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { DateOnly } from '@microsoft/kiota-abstractions';
import { AccountPage } from './account/account-page';
import { ApiService } from './core/api.service';
import { fromBase64Url, toBase64Url } from './core/passkeys';
import { DiscordLinkPage } from './discord/discord-link-page';
import { LeaderboardPage } from './leaderboard/leaderboard-page';

const day = (d: number) => new DateOnly({ year: 2026, month: 12, day: d });
const anonymous = { signedIn: false, passkeys: [], logins: [], providers: ['AniList'] };
const signedIn = {
  signedIn: true,
  displayName: 'Aris',
  passkeys: [{ id: 'abc', name: 'Passkey from 2026-12-08', createdAt: new Date('2026-12-08') }],
  logins: [],
  providers: ['AniList'],
};

describe('AccountPage', () => {
  it('sends an anonymous player to sign in, without offering registration directly', async () => {
    const account = vi.fn().mockResolvedValue(anonymous);
    TestBed.configureTestingModule({ providers: [provideRouter([]), { provide: ApiService, useValue: { account } }] });
    const fixture = TestBed.createComponent(AccountPage);
    await fixture.whenStable();

    const el = fixture.nativeElement as HTMLElement;
    const links = [...el.querySelectorAll('a')].map((a) => a.getAttribute('href'));
    expect(links).toContain('/signin');
    expect(links).not.toContain('/register');
    expect(links.some((h) => h?.startsWith('/auth/external'))).toBe(false);
    expect(el.textContent).toContain('playing anonymously');
  });

  it('says so after a passkey sign-in and after registering', async () => {
    const account = vi.fn().mockResolvedValue(signedIn);
    TestBed.configureTestingModule({ providers: [provideRouter([]), { provide: ApiService, useValue: { account } }] });
    const fixture = TestBed.createComponent(AccountPage);
    fixture.componentRef.setInput('signedIn', 'passkey');
    await fixture.whenStable();
    expect(fixture.nativeElement.querySelector('[role=status]')?.textContent).toContain('Signed in with your passkey');

    const created = TestBed.createComponent(AccountPage);
    created.componentRef.setInput('created', '1');
    await created.whenStable();
    expect(created.nativeElement.querySelector('[role=status]')?.textContent).toContain('Account created');
  });

  it('shows the message from an external login and the account details', async () => {
    const account = vi.fn().mockResolvedValue(signedIn);
    TestBed.configureTestingModule({ providers: [provideRouter([]), { provide: ApiService, useValue: { account } }] });
    const fixture = TestBed.createComponent(AccountPage);
    fixture.componentRef.setInput('signedIn', 'AniList');
    fixture.componentRef.setInput('merged', '2');
    await fixture.whenStable();

    const el = fixture.nativeElement as HTMLElement;
    expect(el.querySelector('[role=status]')?.textContent).toContain('2 grids from this device were added');
    expect(el.textContent).toContain('Signed in as Aris');
    const items = [...el.querySelectorAll('.items li')].map((li) =>
      [...li.children].map((c) => c.textContent?.replace(/\s+/g, ' ').trim()).join(' | '),
    );
    expect(items).toEqual(['Passkey from 2026-12-08 added Dec 8, 2026 | Remove', 'AniList | Link AniList']);
  });

  it('signs out', async () => {
    const account = vi.fn().mockResolvedValueOnce(signedIn).mockResolvedValue(anonymous);
    const logout = vi.fn().mockResolvedValue(undefined);
    TestBed.configureTestingModule({
      providers: [provideRouter([]), { provide: ApiService, useValue: { account, logout } }],
    });
    const fixture = TestBed.createComponent(AccountPage);
    await fixture.whenStable();

    const button = [...(fixture.nativeElement as HTMLElement).querySelectorAll('button')].find(
      (b) => b.textContent?.trim() === 'Sign out',
    )!;
    button.click();
    await fixture.whenStable();

    expect(logout).toHaveBeenCalled();
    expect((fixture.nativeElement as HTMLElement).textContent).toContain('playing anonymously');
  });

  it('deletes the account only after a confirm', async () => {
    const account = vi.fn().mockResolvedValueOnce(signedIn).mockResolvedValue(anonymous);
    const deleteMe = vi.fn().mockResolvedValue(undefined);
    TestBed.configureTestingModule({
      providers: [provideRouter([]), { provide: ApiService, useValue: { account, deleteMe } }],
    });
    const fixture = TestBed.createComponent(AccountPage);
    await fixture.whenStable();
    const el = fixture.nativeElement as HTMLElement;
    const button = (label: string) => [...el.querySelectorAll('button')].find((b) => b.textContent?.trim() === label)!;

    button('Delete my account').click();
    await fixture.whenStable();
    expect(deleteMe).not.toHaveBeenCalled();
    expect(el.textContent).toContain("It can't be undone");

    button('Yes, delete my account').click();
    await fixture.whenStable();
    expect(deleteMe).toHaveBeenCalledTimes(1);
    expect(el.textContent).toContain('Your account and all its data have been deleted');
  });
});

describe('AccountPage Discord section', () => {
  it('shows the linked Discord user and unlinks it', async () => {
    const account = vi.fn().mockResolvedValue(anonymous);
    const discordStatus = vi.fn().mockResolvedValue({ enabled: true, username: 'aris', autopostServers: 2 });
    const unlinkDiscord = vi.fn().mockResolvedValue({ enabled: true, username: null, autopostServers: 0 });
    TestBed.configureTestingModule({
      providers: [provideRouter([]), { provide: ApiService, useValue: { account, discordStatus, unlinkDiscord } }],
    });
    const fixture = TestBed.createComponent(AccountPage);
    await fixture.whenStable();

    const el = fixture.nativeElement as HTMLElement;
    expect(el.textContent?.replace(/\s+/g, ' ')).toContain('aris autoposts in 2 servers');
    [...el.querySelectorAll('button')].find((b) => b.textContent?.trim() === 'Unlink')!.click();
    await fixture.whenStable();

    expect(unlinkDiscord).toHaveBeenCalled();
    expect(el.textContent).toContain('Discord unlinked.');
    expect(el.textContent).toContain('Not linked.');
  });

  it('hides the section when the bot is off', async () => {
    const account = vi.fn().mockResolvedValue(anonymous);
    const discordStatus = vi.fn().mockResolvedValue({ enabled: false, username: null, autopostServers: 0 });
    TestBed.configureTestingModule({
      providers: [provideRouter([]), { provide: ApiService, useValue: { account, discordStatus } }],
    });
    const fixture = TestBed.createComponent(AccountPage);
    await fixture.whenStable();

    expect((fixture.nativeElement as HTMLElement).textContent).not.toContain('Discord');
  });
});

/** Lets the page's loads finish and render. */
async function settle(fixture: { whenStable(): Promise<unknown> }): Promise<void> {
  for (let i = 0; i < 3; i++) {
    await new Promise((resolve) => setTimeout(resolve));
    await fixture.whenStable();
  }
}

describe('DiscordLinkPage', () => {
  it('links to the signed-in account on confirm', async () => {
    const account = vi.fn().mockResolvedValue(signedIn);
    const discordLinkPreview = vi.fn().mockResolvedValue({ username: 'aris', alreadyLinked: false });
    const linkDiscord = vi.fn().mockResolvedValue({ enabled: true, username: 'aris', autopostServers: 0 });
    TestBed.configureTestingModule({
      providers: [provideRouter([]), { provide: ApiService, useValue: { account, discordLinkPreview, linkDiscord } }],
    });
    const fixture = TestBed.createComponent(DiscordLinkPage);
    fixture.componentRef.setInput('token', 'abc');
    await settle(fixture);

    const el = fixture.nativeElement as HTMLElement;
    expect(discordLinkPreview).toHaveBeenCalledWith('abc');
    expect(el.textContent).toContain('to your account');
    expect(el.textContent).toContain('Aris');
    expect(el.querySelector('.warn')).toBeNull();
    const button = el.querySelector('button')!;
    expect(button.textContent?.trim()).toBe('Link aris');
    button.click();
    await fixture.whenStable();

    expect(linkDiscord).toHaveBeenCalledWith('abc');
    expect(el.querySelector('[role=status]')?.textContent).toContain('Linked to aris.');
  });

  it('warns an anonymous browser and offers to sign in first, coming back to the link', async () => {
    const account = vi.fn().mockResolvedValue(anonymous);
    const discordLinkPreview = vi.fn().mockResolvedValue({ username: 'aris', alreadyLinked: false });
    const linkDiscord = vi.fn().mockResolvedValue({ enabled: true, username: 'aris', autopostServers: 0 });
    TestBed.configureTestingModule({
      providers: [provideRouter([]), { provide: ApiService, useValue: { account, discordLinkPreview, linkDiscord } }],
    });
    const fixture = TestBed.createComponent(DiscordLinkPage);
    fixture.componentRef.setInput('token', 'a/b+c');
    await settle(fixture);

    const el = fixture.nativeElement as HTMLElement;
    expect(el.querySelector('.warn')?.textContent).toContain("You're not signed in in this browser.");
    const signIn = el.querySelector<HTMLAnchorElement>('.warn a')!;
    expect(signIn.textContent?.trim()).toBe('Sign in, then link');
    const href = new URL(signIn.href, 'http://localhost');
    expect(href.pathname).toBe('/signin');
    expect(href.searchParams.get('returnUrl')).toBe('/link/discord?token=a%2Fb%2Bc');

    const anyway = [...el.querySelectorAll('button')].find((b) => b.textContent?.includes('to this browser'))!;
    expect(anyway.textContent?.trim()).toBe('Link aris to this browser');
    anyway.click();
    await fixture.whenStable();
    expect(linkDiscord).toHaveBeenCalledWith('a/b+c');
  });

  it('explains an expired link', async () => {
    const discordLinkPreview = vi.fn().mockRejectedValue({ responseStatusCode: 400, detail: 'Run /animegrid link again.' });
    TestBed.configureTestingModule({
      providers: [provideRouter([]), { provide: ApiService, useValue: { discordLinkPreview } }],
    });
    const fixture = TestBed.createComponent(DiscordLinkPage);
    fixture.componentRef.setInput('token', 'old');
    await settle(fixture);

    const el = fixture.nativeElement as HTMLElement;
    expect(el.querySelector('[role=alert]')?.textContent).toContain("This link has expired or isn't valid.");
    expect(el.textContent).toContain('/animegrid link');
  });
});

describe('LeaderboardPage', () => {
  it('ranks players, marks the current player and invites anonymous players', async () => {
    const leaderboard = vi.fn().mockResolvedValue({
      period: 'Day',
      from: day(8),
      to: day(8),
      totalPlayers: 3,
      lines: [
        { rank: 1, displayName: 'Mei', score: 512, guessCount: 9, played: 1, isMe: false },
        { rank: 2, displayName: 'Ren', score: 300, guessCount: 11, played: 1, isMe: false },
      ],
      me: { rank: 3, displayName: 'Aris', score: 100, guessCount: 15, played: 1, isMe: true },
    });
    const account = vi.fn().mockResolvedValue(anonymous);
    TestBed.configureTestingModule({
      providers: [provideRouter([]), { provide: ApiService, useValue: { leaderboard, account } }],
    });
    const fixture = TestBed.createComponent(LeaderboardPage);
    await fixture.whenStable();

    const el = fixture.nativeElement as HTMLElement;
    const rows = [...el.querySelectorAll('tbody tr')].map((r) =>
      [...r.querySelectorAll('td')].map((c) => c.textContent?.trim()).join(' | '),
    );
    expect(rows).toEqual(['1 | Mei | 512 | 9', '2 | Ren | 300 | 11', '…', '3 | Aris (you) | 100 | 15']);
    expect(el.textContent).toContain('Only players with an account are listed');
    expect(leaderboard).toHaveBeenCalledWith('Day');
  });
});

describe('base64url', () => {
  it('round-trips bytes', () => {
    const bytes = new Uint8Array([0, 1, 250, 251, 252, 253, 254, 255]);
    const encoded = toBase64Url(bytes.buffer);
    expect(encoded).not.toMatch(/[+/=]/);
    expect([...new Uint8Array(fromBase64Url(encoded))]).toEqual([...bytes]);
  });
});
