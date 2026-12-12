import { ChangeDetectionStrategy, Component, inject, OnInit, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { ApiService } from '../core/api.service';
import { Skeleton, SkeletonRegion } from '../shared/skeleton';

/** What the Discord bot does and how to use it, with the invite link. */
@Component({
  selector: 'app-discord-page',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [RouterLink, Skeleton, SkeletonRegion],
  template: `
    <h2>Discord bot</h2>
    <p class="lead">
      The Anime Grid bot brings the daily puzzle to your Discord server. It announces each new grid, and players can post
      their results, spoiler-blurred, so nobody gets the answers handed to them.
    </p>

    @if (inviteUrl(); as url) {
      <p><a class="button" [href]="url" target="_blank" rel="noopener">Add the bot to your server</a></p>
      <p class="note">
        Needs the Manage Server permission on that server. The bot asks only to view channels, send messages, embed
        links and attach files.
      </p>
    } @else if (loaded()) {
      <p class="note">The bot isn't available on this site right now.</p>
    } @else {
      <app-skeleton-region label="Loading the invite link…">
        <p><app-skeleton shape="block" width="16rem" height="2.75rem" /></p>
      </app-skeleton-region>
    }

    <h3>For players</h3>
    <p>
      First link Discord to the browser you play in, so the bot knows which grids are yours. You don't need an account
      for this.
    </p>
    <dl>
      <dt><code>/animegrid link</code></dt>
      <dd>
        Gives you a private link (only you see it, valid for 10 minutes). Open it on the device you play on and confirm.
        You can check or remove the link on your <a routerLink="/account">account page</a>.
      </dd>

      <dt><code>/animegrid result</code></dt>
      <dd>
        Posts your result for today's grid in this server, once. You have to have finished the grid first.
        <div class="example">Example: <code>/animegrid result date:2026-12-01</code> posts an archive grid you played.</div>
      </dd>

      <dt><code>/animegrid-autopost state:on</code></dt>
      <dd>
        From now on, posts your result in this server automatically whenever you finish the daily grid. Turn it on in
        each server you want it in; <code>state:off</code> stops it there.
      </dd>

      <dt><code>/animegrid unlink</code></dt>
      <dd>Removes the link between Discord and your player, and stops all automatic posts.</dd>
    </dl>

    <h3>What a result looks like</h3>
    <p>
      A short message with your name, your score, mistakes and guesses, plus a picture of your grid. The picture is posted
      as a spoiler, so people only see the covers if they click it. Results never ping anyone.
    </p>

    <h3>For server managers</h3>
    <p>These need the Manage Server permission. Nothing is posted until a channel is picked.</p>
    <dl>
      <dt><code>/animegrid channel channel:#anime-grid</code></dt>
      <dd>Where the bot posts announcements and results.</dd>

      <dt><code>/animegrid announce state:on</code></dt>
      <dd>Announces each new daily grid with a link to play.</dd>

      <dt><code>/animegrid announce-role role:@Grid</code></dt>
      <dd>Pings a role with the announcement. Leave the role out to ping nobody.</dd>

      <dt><code>/animegrid announce-labels state:on</code></dt>
      <dd>Shows the grid's rows and columns in the announcement, not just the link.</dd>

      <dt><code>/animegrid results state:off</code></dt>
      <dd>Stops all player results in this server, automatic and manual. Results are allowed by default.</dd>
    </dl>
    <p>
      To control who may use the commands, open Server Settings, Integrations, Anime Grid in Discord. Permissions there
      are per command, so <code>/animegrid-autopost</code> can be limited separately from <code>/animegrid</code>.
    </p>

    <h3>Privacy</h3>
    <p>
      When you link, the site stores your Discord user ID and name, and which servers you turned autopost on in. Unlinking
      or deleting your data removes them. Details are in the <a routerLink="/privacy">privacy policy</a>.
    </p>
  `,
  styles: `
    h3 { font-size: 1rem; margin: 1.5rem 0 0.25rem; }
    dt { margin-top: 0.75rem; }
    dd { margin: 0.25rem 0 0 1rem; }
    .example { margin-top: 0.25rem; font-size: 0.9rem; color: var(--muted); }
    .note { font-size: 0.85rem; color: var(--muted); }
    .button { display: inline-block; padding: 0.5rem 1rem; border: 1px solid var(--fg); background: var(--fg); color: var(--bg);
      text-decoration: none; min-height: 2.75rem; box-sizing: border-box; line-height: 1.6; }
  `,
})
export class DiscordPage implements OnInit {
  private readonly api = inject(ApiService);

  readonly inviteUrl = signal<string | null>(null);
  readonly loaded = signal(false);

  async ngOnInit(): Promise<void> {
    try {
      const status = await this.api.discordStatus();
      this.inviteUrl.set(status.enabled ? (status.inviteUrl ?? null) : null);
    } catch {
      // Without the status the page still explains the commands; only the button is missing.
    } finally {
      this.loaded.set(true);
    }
  }
}
