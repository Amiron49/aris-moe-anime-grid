import { ChangeDetectionStrategy, Component, OnInit, inject, input, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { DiscordLinkPreviewDto } from '../api/models';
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
      } @else {
        <p>
          Link the Discord user <strong>{{ p.username }}</strong> to the grids you play on this device? The bot can
          then post your results in Discord servers where you ask it to. Your results are posted under a spoiler and
          never ping anyone.
        </p>
        <button type="button" (click)="confirm()" [disabled]="busy()">Link {{ p.username }}</button>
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
    button { font: inherit; padding: 0.35rem 0.75rem; border: 1px solid var(--fg); background: var(--bg); cursor: pointer;
      min-height: 44px; }
    button:disabled { opacity: 0.5; cursor: default; }
    .note { font-size: 0.85rem; color: var(--muted); }
  `,
})
export class DiscordLinkPage implements OnInit {
  private readonly api = inject(ApiService);

  /** From the link the bot sent. */
  readonly token = input<string>();

  readonly preview = signal<DiscordLinkPreviewDto | null>(null);
  readonly done = signal<string | null>(null);
  readonly problem = signal<string | null>(null);
  readonly busy = signal(false);

  async ngOnInit(): Promise<void> {
    const token = this.token();
    if (!token) {
      this.problem.set("This link isn't complete.");
      return;
    }
    try {
      this.preview.set(await this.api.discordLinkPreview(token));
    } catch (e) {
      this.problem.set(linkError(e));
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
  if (status === 409) return 'This Discord user is already linked to another account. Sign in to that account, or unlink Discord there first.';
  return errorMessage(e);
}
