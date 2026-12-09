import { ChangeDetectionStrategy, Component, OnInit, computed, inject, input, signal } from '@angular/core';
import { DatePipe } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { DiscordStatusDto } from '../api/models';
import { AccountStore } from '../core/account.store';
import { ApiService, errorMessage, exportUrl, externalLoginUrl } from '../core/api.service';
import { createPasskey, passkeysSupported } from '../core/passkeys';
import { TitleLanguage, TitleService, titleLanguages } from '../core/titles';
import { Loading, Skeleton, SkeletonRegion } from '../shared/skeleton';

const providerLabels: Record<string, string> = { AniList: 'AniList', MyAnimeList: 'MyAnimeList', passkey: 'your passkey' };

@Component({
  selector: 'app-account-page',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [DatePipe, FormsModule, Loading, RouterLink, Skeleton, SkeletonRegion],
  template: `
    <h2>Account</h2>
    @if (message()) {
      <p class="message" role="status">{{ message() }}</p>
    }
    @if (problem()) {
      <p class="problem" role="alert">{{ problem() }}</p>
    }

    @if (account(); as a) {
      <div [appLoading]="!loaded()">
      @if (a.signedIn) {
        <p>Signed in as <strong>{{ a.displayName }}</strong>. Your grids, stats and streaks follow you to any device you sign in on.</p>

        <section>
          <h3>Display name</h3>
          <p class="note">Shown on the <a routerLink="/leaderboard">leaderboard</a>.</p>
          <form (ngSubmit)="saveName()" class="row">
            <label for="display-name" class="visually-hidden">Display name</label>
            <input
              id="display-name"
              name="displayName"
              [(ngModel)]="nameInput"
              [disabled]="locked()"
              maxlength="24"
              autocomplete="nickname" />
            <button type="submit" [disabled]="locked() || nameInput === a.displayName">Save</button>
          </form>
        </section>

        <section>
          <h3>Passkeys</h3>
          <ul class="items">
            @for (p of a.passkeys ?? []; track p.id) {
              <li>
                <span>{{ p.name || 'Passkey' }} <span class="note">added {{ p.createdAt | date: 'mediumDate' }}</span></span>
                <button type="button" (click)="removePasskey(p.id!)" [disabled]="locked()">Remove</button>
              </li>
            }
          </ul>
          @if (supported) {
            <button type="button" (click)="addPasskey()" [disabled]="locked()">Add a passkey on this device</button>
          }
        </section>

        @if (a.providers?.length) {
          <section>
            <h3>Linked logins</h3>
            <ul class="items">
              @for (p of a.providers ?? []; track p) {
                <li>
                  <span>{{ label(p) }}</span>
                  @if (a.logins?.includes(p)) {
                    <button type="button" (click)="unlink(p)" [disabled]="locked()">Unlink</button>
                  } @else {
                    <a class="button" [href]="loginUrl(p)">Link {{ label(p) }}</a>
                  }
                </li>
              }
            </ul>
          </section>
        }

        <section>
          <button type="button" (click)="signOut()" [disabled]="locked()">Sign out</button>
          <p class="note">Signing out keeps your account and starts a fresh anonymous player on this device.</p>
        </section>

        <section>
          <h3>Delete account</h3>
          @if (confirmingDelete()) {
            <p>
              This deletes your account, its passkeys and linked logins, your Discord link, and every grid and guess,
              on all devices. It can't be undone. You might want to
              <a [href]="exportUrl" download>download your data</a> first.
            </p>
            <button type="button" class="danger" (click)="deleteAccount()" [disabled]="locked()">
              Yes, delete my account
            </button>
            <button type="button" (click)="confirmingDelete.set(false)" [disabled]="locked()">Cancel</button>
          } @else {
            <button type="button" (click)="confirmingDelete.set(true)" [disabled]="locked()">Delete my account</button>
          }
        </section>
      } @else {
        <p>
          You're playing anonymously: your progress lives in a cookie on this device. An account keeps your grids,
          stats and streaks on every device and puts you on the <a routerLink="/leaderboard">leaderboard</a>. What you
          played here comes along.
        </p>

        <p><a class="button" routerLink="/signin">Sign in</a></p>
      }

      <section>
        <h3 id="title-language">Anime titles</h3>
        <div class="choices" role="radiogroup" aria-labelledby="title-language">
          @for (option of titleLanguages; track option.value) {
            <label>
              <input
                type="radio"
                name="titleLanguage"
                [value]="option.value"
                [checked]="titles.language() === option.value"
                [disabled]="locked()"
                (change)="setTitleLanguage(option.value)" />
              {{ option.label }}
              <span class="note" [attr.lang]="option.value === 'Japanese' ? 'ja' : null">{{ option.example }}</span>
            </label>
          }
        </div>
        <p class="note">
          Used in search, the grid and the answers. Anime without an English or Japanese title show the romaji one.
          Title clues like "One-word romaji title" always go by the romaji title, which the search shows in small.
        </p>
      </section>

      @if (discord()?.enabled) {
        <section>
          <h3>Discord</h3>
          @if (discord()!.username; as username) {
            <ul class="items">
              <li>
                <span>
                  {{ username }}
                  <span class="note">
                    @switch (discord()!.autopostServers ?? 0) {
                      @case (0) { posts only when you ask }
                      @case (1) { autoposts in 1 server }
                      @default { autoposts in {{ discord()!.autopostServers }} servers }
                    }
                  </span>
                </span>
                <button type="button" (click)="unlinkDiscord()" [disabled]="locked()">Unlink</button>
              </li>
            </ul>
          } @else {
            <p class="note">
              Not linked. Run <code>/animegrid link</code> in a Discord server that has the Anime Grid bot, then open
              the link it gives you on this device. <a routerLink="/discord">How the bot works</a>
            </p>
          }
        </section>
      }
      </div>
    } @else if (loadError()) {
      <p role="alert">{{ loadError() }}</p>
    } @else {
      <app-skeleton-region label="Loading your account…">
        <p><app-skeleton width="95%" /><br /><app-skeleton width="60%" /></p>
        <section>
          <h3>Display name</h3>
          <p class="note"><app-skeleton width="14em" /></p>
          <div class="row">
            <input aria-label="Display name" disabled />
            <button type="button" disabled>Save</button>
          </div>
        </section>
        <section>
          <h3>Passkeys</h3>
          <ul class="items">
            <li><app-skeleton width="12em" /><button type="button" disabled>Remove</button></li>
          </ul>
          <button type="button" disabled>Add a passkey on this device</button>
        </section>
        <section>
          <button type="button" disabled>Sign out</button>
          <p class="note"><app-skeleton width="80%" /></p>
        </section>
      </app-skeleton-region>
    }
  `,
  styles: `
    section { margin: 1.25rem 0; }
    .row { display: flex; gap: 0.5rem; flex-wrap: wrap; align-items: center; }
    .column { display: flex; flex-direction: column; gap: 0.35rem; }
    .choices { display: flex; flex-direction: column; gap: 0.25rem; }
    .choices label { display: flex; align-items: center; gap: 0.5rem; min-height: 44px; cursor: pointer; }
    .choices input { min-width: 0; }
    input { font: inherit; padding: 0.35rem 0.5rem; border: 1px solid var(--fg); min-width: 12rem; }
    button, .button { font: inherit; padding: 0.35rem 0.75rem; border: 1px solid var(--fg); background: var(--bg); color: var(--fg);
      cursor: pointer; text-decoration: none; display: inline-block; margin: 0.25rem 0.5rem 0.25rem 0; }
    button:disabled { opacity: 0.5; cursor: default; }
    .items { list-style: none; padding: 0; margin: 0 0 0.5rem; }
    .items li { display: flex; justify-content: space-between; align-items: center; gap: 1rem;
      border-bottom: 1px solid var(--line); padding: 0.25rem 0; }
    .note { font-size: 0.85rem; color: var(--muted); }
    button.danger { background: var(--fg); color: var(--bg); }
    .message { border: 1px solid var(--fg); padding: 0.5rem; }
    .problem { border: 2px solid var(--danger); padding: 0.5rem; }
    .visually-hidden { position: absolute; width: 1px; height: 1px; overflow: hidden; clip: rect(0 0 0 0); }
  `,
})
export class AccountPage implements OnInit {
  private readonly api = inject(ApiService);
  private readonly store = inject(AccountStore);
  protected readonly titles = inject(TitleService);
  protected readonly titleLanguages = titleLanguages;

  /** Set by the server after an AniList or MyAnimeList login. */
  readonly error = input<string>();
  readonly signedIn = input<string>();
  readonly merged = input<string>();
  /** Set by the register page after a passkey account was created. */
  readonly created = input<string>();

  readonly account = computed(() => this.store.account());
  readonly busy = signal(false);
  /** False until this page's own refresh is in; an account shown before that is from the header and may be stale. */
  readonly loaded = signal(false);
  /** Buttons and inputs that change something wait for the account to load and for the last change to finish. */
  readonly locked = computed(() => this.busy() || !this.loaded());
  readonly confirmingDelete = signal(false);
  readonly exportUrl = exportUrl;
  readonly message = signal<string | null>(null);
  readonly problem = signal<string | null>(null);
  readonly loadError = signal<string | null>(null);
  readonly discord = signal<DiscordStatusDto | null>(null);
  readonly supported = passkeysSupported();
  nameInput = '';

  async ngOnInit(): Promise<void> {
    if (this.error()) this.problem.set(this.error()!);
    if (this.signedIn()) this.message.set(signedInMessage(this.label(this.signedIn()!), Number(this.merged() ?? 0)));
    if (this.created()) this.message.set('Account created. This device signs in with its passkey from now on.');

    void this.loadDiscord();

    const account = await this.store.refresh();
    if (!account) this.loadError.set('Could not reach the server.');
    else this.nameInput = account.displayName ?? '';
    this.loaded.set(true);
  }

  label(provider: string): string {
    return providerLabels[provider] ?? provider;
  }

  loginUrl(provider: string): string {
    return externalLoginUrl(provider);
  }

  addPasskey(): Promise<void> {
    return this.run(async () => {
      this.store.set(await createPasskey());
      this.message.set('Passkey added.');
    });
  }

  saveName(): Promise<void> {
    return this.run(async () => {
      this.store.set(await this.api.setDisplayName(this.nameInput));
      this.nameInput = this.store.account()?.displayName ?? this.nameInput;
      this.message.set('Display name saved.');
    });
  }

  removePasskey(id: string): Promise<void> {
    return this.run(async () => {
      this.store.set(await this.api.removePasskey(id));
      this.message.set('Passkey removed.');
    });
  }

  unlink(provider: string): Promise<void> {
    return this.run(async () => {
      this.store.set(await this.api.removeLogin(provider));
      this.message.set(`${this.label(provider)} unlinked.`);
    });
  }

  setTitleLanguage(language: TitleLanguage): Promise<void> {
    return this.run(async () => {
      await this.titles.set(language);
      this.message.set('Title language saved.');
    });
  }

  unlinkDiscord(): Promise<void> {
    return this.run(async () => {
      this.discord.set(await this.api.unlinkDiscord());
      this.message.set('Discord unlinked.');
    });
  }

  deleteAccount(): Promise<void> {
    return this.run(async () => {
      await this.api.deleteMe();
      this.confirmingDelete.set(false);
      await this.store.refresh();
      this.nameInput = '';
      await this.loadDiscord();
      this.message.set('Your account and all its data have been deleted. You are now playing anonymously.');
    });
  }

  signOut(): Promise<void> {
    return this.run(async () => {
      await this.api.logout();
      await this.store.refresh();
      this.nameInput = '';
      await this.loadDiscord();
      this.message.set('Signed out. You are now playing anonymously on this device.');
    });
  }

  /** Discord is optional: if it is off or can't be reached, the section just doesn't show. */
  private async loadDiscord(): Promise<void> {
    try {
      this.discord.set(await this.api.discordStatus());
    } catch {
      this.discord.set(null);
    }
  }

  private async run(action: () => Promise<void>): Promise<void> {
    this.busy.set(true);
    this.message.set(null);
    this.problem.set(null);
    try {
      await action();
    } catch (e) {
      this.problem.set(e instanceof Error && !('responseStatusCode' in e) ? e.message : errorMessage(e));
    } finally {
      this.busy.set(false);
    }
  }
}

function signedInMessage(via: string, merged: number): string {
  const moved = merged === 1 ? '1 grid from this device was' : `${merged} grids from this device were`;
  return merged > 0 ? `Signed in with ${via}. ${moved} added to your account.` : `Signed in with ${via}.`;
}
