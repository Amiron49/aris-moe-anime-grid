import { ChangeDetectionStrategy, Component, OnInit, computed, inject, input, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { DiscordLinkPreviewDto } from '../api/models';
import { AccountStore } from '../core/account.store';
import { ApiService, errorMessage } from '../core/api.service';
import { Skeleton, SkeletonRegion } from '../shared/skeleton';

/**
 * Where /animegrid link in Discord sends the player. Shows who the link is for and ties that Discord user to this
 * browser's player once they confirm.
 */
@Component({
  selector: 'app-discord-link-page',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [RouterLink, Skeleton, SkeletonRegion],
  template: `
    <h2>Link Discord</h2>
    @if (done(); as username) {
      <p role="status">
        <strong>Linked to {{ username }}.</strong> Back in Discord, use <code>/animegrid result</code> to post a grid, or
        <code>/animegrid-autopost</code> to post every daily grid you finish in that server.
      </p>
      <p><a routerLink="/">Play today's grid</a></p>
    } @else if (preview(); as p) {
      @if (p.alreadyLinked) {
        <p>This device is already linked to <strong>{{ p.username }}</strong>. Nothing to do.</p>
        <p><a routerLink="/">Play today's grid</a></p>
      } @else if (account()?.signedIn) {
        <p>
          Link the Discord user <strong>{{ p.username }}</strong> to your account
          <strong>{{ account()!.displayName }}</strong>? The bot can then post your results in Discord servers where you
          ask it to. Your results are posted under a spoiler and never ping anyone.
        </p>
        <button type="button" (click)="confirm()" [disabled]="busy()">Link {{ p.username }}</button>
        <p class="note">
          Only link a Discord account that's yours. You can unlink any time on the
          <a routerLink="/account">account page</a> or with <code>/animegrid unlink</code>.
        </p>
      } @else {
        <div class="warn" role="note">
          <p><strong>You're not signed in in this browser.</strong></p>
          <p>
            If you have an account, sign in here first, or the link goes to an anonymous player instead of your account.
            On a phone, Discord often opens links in its own browser, which doesn't share your sign-in with Safari or
            Chrome. You can also copy this link and open it in the browser you play in.
          </p>
          <p class="actions">
            <a class="button primary" routerLink="/signin" [queryParams]="{ returnUrl: here() }">Sign in, then link</a>
            <button type="button" (click)="copy()">{{ copyLabel() }}</button>
          </p>
        </div>
        <p>
          No account? Link the Discord user <strong>{{ p.username }}</strong> to the grids you play anonymously in this
          browser. The bot can then post your results in Discord servers where you ask it to. Your results are posted
          under a spoiler and never ping anyone.
        </p>
        <button type="button" (click)="confirm()" [disabled]="busy()">Link {{ p.username }} to this browser</button>
        <p class="note">
          Only link a Discord account that's yours. You can unlink any time on the
          <a routerLink="/account">account page</a> or with <code>/animegrid unlink</code>.
        </p>
      }
    } @else if (problem()) {
      <p role="alert">{{ problem() }}</p>
      <p class="note">Links work for 10 minutes. Run <code>/animegrid link</code> in Discord again for a new one.</p>
    } @else {
      <app-skeleton-region label="Checking the link…">
        <p><app-skeleton width="95%" /><br /><app-skeleton width="90%" /><br /><app-skeleton width="40%" /></p>
        <button type="button" disabled>Link</button>
      </app-skeleton-region>
    }
  `,
  styles: `
    .warn { border: 2px solid var(--fg); padding: 0 0.75rem; margin: 1rem 0; }
    .actions { display: flex; flex-wrap: wrap; gap: 0.5rem; }
    .button { display: inline-flex; align-items: center; font: inherit; padding: 0.35rem 0.75rem; border: 1px solid var(--fg);
      background: var(--bg); color: var(--fg); text-decoration: none; min-height: 2.75rem; box-sizing: border-box; }
    .button.primary { background: var(--fg); color: var(--bg); }
    button { font: inherit; padding: 0.35rem 0.75rem; border: 1px solid var(--fg); background: var(--bg); cursor: pointer;
      min-height: 2.75rem; }
    button:disabled { opacity: 0.5; cursor: default; }
    .note { font-size: 0.85rem; color: var(--muted); }
  `,
})
export class DiscordLinkPage implements OnInit {
  private readonly api = inject(ApiService);
  private readonly store = inject(AccountStore);

  /** From the link the bot sent. */
  readonly token = input<string>();

  readonly preview = signal<DiscordLinkPreviewDto | null>(null);
  readonly done = signal<string | null>(null);
  readonly problem = signal<string | null>(null);
  readonly busy = signal(false);
  readonly copyLabel = signal('Copy this link');
  /** Who this browser is signed in as; a phone's Discord browser usually isn't signed in even when Safari is. */
  readonly account = computed(() => this.store.account());
  /** This page, to come back to after signing in. */
  readonly here = computed(() => `/link/discord?token=${encodeURIComponent(this.token() ?? '')}`);

  async ngOnInit(): Promise<void> {
    const token = this.token();
    if (!token) {
      this.problem.set("This link isn't complete.");
      return;
    }
    try {
      const [preview] = await Promise.all([this.api.discordLinkPreview(token), this.store.refresh()]);
      this.preview.set(preview);
    } catch (e) {
      this.problem.set(linkError(e));
    }
  }

  async copy(): Promise<void> {
    try {
      await navigator.clipboard.writeText(location.origin + this.here());
      this.copyLabel.set('Link copied');
    } catch {
      this.copyLabel.set("Couldn't copy: use the browser's share button");
    }
  }

  async confirm(): Promise<void> {
    this.busy.set(true);
    this.problem.set(null);
    try {
      const status = await this.api.linkDiscord(this.token()!);
      this.done.set(status.username ?? this.preview()?.username ?? 'Discord');
    } catch (e) {
      this.preview.set(null);
      this.problem.set(linkError(e));
    } finally {
      this.busy.set(false);
    }
  }
}

function linkError(e: unknown): string {
  const status = (e as { responseStatusCode?: number })?.responseStatusCode;
  if (status === 404) return "Discord isn't set up on this site.";
  if (status === 400) return "This link has expired or isn't valid.";
  if (status === 409)
    return 'This Discord user is already linked to an account. Sign in to that account in this browser, or open the link in the browser where you are signed in.';
  return errorMessage(e);
}
