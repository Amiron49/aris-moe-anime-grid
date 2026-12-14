import { ChangeDetectionStrategy, Component, OnInit, inject, signal } from '@angular/core';
import { DatePipe } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { AdminDiscordDto, AdminDiscordPostDto } from '../api/models';
import { ApiService, errorMessage } from '../core/api.service';

/**
 * The Discord servers that set up the bot (their settings and how their posts went) and the bot's recent posts, so an
 * admin can see why something wasn't posted and send a failed post again.
 */
@Component({
  selector: 'app-admin-discord',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [DatePipe, FormsModule],
  template: `
    @if (problem()) {
      <p class="problem" role="alert">{{ problem() }}</p>
    }

    <form class="row" (ngSubmit)="load()">
      <label for="discord-query" class="visually-hidden">Filter</label>
      <input id="discord-query" name="q" [(ngModel)]="query" placeholder="Server or channel name, or an ID" />
      <label><input type="checkbox" name="failedOnly" [(ngModel)]="failedOnly" /> Only failed posts</label>
      <button type="submit" [disabled]="busy()">Filter</button>
    </form>

    @if (overview(); as o) {
      @if (!o.enabled) {
        <p class="note">The bot is turned off (<code>Discord__Enabled</code>).</p>
      }
      <h3>Servers ({{ o.servers?.length ?? 0 }})</h3>
      <p class="note">{{ o.linkedUsers }} Discord users linked to a player. Names come from Discord and are cached for a few hours.</p>
      @if (o.servers?.length) {
        <div class="scroll">
          <table>
            <thead>
              <tr>
                <th scope="col">Server</th>
                <th scope="col">Channel</th>
                <th scope="col">Posts</th>
                <th scope="col">Autopost</th>
                <th scope="col">Sent / waiting / failed</th>
              </tr>
            </thead>
            <tbody>
              @for (s of o.servers; track s.guildId) {
                <tr>
                  <td>
                    {{ s.name ?? 'Unknown server' }}
                    <div class="id">{{ s.guildId }}</div>
                  </td>
                  <td>
                    @if (s.channelId) {
                      #{{ s.channelName ?? 'unknown' }}
                      <div class="id">{{ s.channelId }}</div>
                    } @else {
                      <strong class="warn">No channel</strong>
                      <div class="note">Nothing is posted. Set one with /animegrid channel.</div>
                    }
                  </td>
                  <td>
                    <ul class="flags">
                      <li [class.off]="!s.announceEnabled">Daily puzzle{{ s.announceEnabled && s.announceRoleId ? ' (pings a role)' : '' }}</li>
                      <li [class.off]="!s.announceEnabled || !s.announceLabels">Rows and columns</li>
                      <li [class.off]="!s.resultsEnabled">Players' results</li>
                      <li [class.off]="!s.announceVotes">Votes</li>
                    </ul>
                  </td>
                  <td>{{ s.autopostPlayers }}</td>
                  <td>{{ s.sent }} / {{ s.pending }} / <span [class.warn]="s.failed">{{ s.failed }}</span></td>
                </tr>
              }
            </tbody>
          </table>
        </div>
      } @else {
        <p class="note">No server matches.</p>
      }

      <h3>Recent posts</h3>
      <p class="note">Sent posts are kept for 7 days. A failed post can be sent again to the server's current channel.</p>
      @if (o.posts?.length) {
        <div class="scroll">
          <table>
            <thead>
              <tr>
                <th scope="col">Queued</th>
                <th scope="col">Kind</th>
                <th scope="col">Server</th>
                <th scope="col">Status</th>
                <th scope="col"></th>
              </tr>
            </thead>
            <tbody>
              @for (p of o.posts; track p.id) {
                <tr>
                  <td>{{ p.createdAt | date: 'short' }}</td>
                  <td>{{ p.kind }}</td>
                  <td>{{ p.guildName ?? p.guildId }}</td>
                  <td>
                    @if (p.sentAt) {
                      Sent {{ p.sentAt | date: 'short' }}
                    } @else if (p.errorEscaped) {
                      <span class="warn">Failed: {{ p.errorEscaped }}</span>
                    } @else {
                      Waiting ({{ p.attempts }} {{ p.attempts === 1 ? 'try' : 'tries' }}, next {{ p.nextAttemptAt | date: 'shortTime' }})
                    }
                  </td>
                  <td>
                    @if (!p.sentAt && p.errorEscaped) {
                      <button type="button" [disabled]="busy()" (click)="retry(p)">Send again</button>
                    }
                  </td>
                </tr>
              }
            </tbody>
          </table>
        </div>
      } @else {
        <p class="note">No posts.</p>
      }
    }
  `,
  styles: `
    h3 { font-size: 1rem; margin: 1.25rem 0 0.5rem; }
    .note { font-size: 0.85rem; color: var(--muted); max-width: 44rem; }
    .row { display: flex; gap: 0.5rem; flex-wrap: wrap; align-items: center; }
    input { font: inherit; padding: 0.3rem 0.45rem; border: 1px solid var(--fg); }
    input[type='checkbox'] { padding: 0; }
    #discord-query { min-width: 16rem; }
    button { font: inherit; padding: 0.3rem 0.7rem; border: 1px solid var(--fg); background: var(--bg); cursor: pointer; }
    button:disabled { opacity: 0.5; cursor: default; }
    .scroll { overflow-x: auto; }
    table { border-collapse: collapse; font-size: 0.9rem; }
    th, td { text-align: left; vertical-align: top; padding: 0.35rem 0.75rem 0.35rem 0; border-bottom: 1px solid var(--muted); }
    .id { font-size: 0.75rem; color: var(--muted); font-family: monospace; }
    .flags { list-style: none; margin: 0; padding: 0; }
    .flags li::before { content: '✓ '; }
    .flags li.off { color: var(--muted); text-decoration: line-through; }
    .flags li.off::before { content: '✗ '; }
    .warn { color: var(--danger); }
    .problem { border: 2px solid var(--danger); padding: 0.5rem; }
    .visually-hidden { position: absolute; width: 1px; height: 1px; overflow: hidden; clip: rect(0 0 0 0); }
  `,
})
export class AdminDiscord implements OnInit {
  private readonly api = inject(ApiService);

  readonly overview = signal<AdminDiscordDto | null>(null);
  readonly busy = signal(false);
  readonly problem = signal<string | null>(null);

  query = '';
  failedOnly = false;

  async ngOnInit(): Promise<void> {
    await this.load();
  }

  async load(): Promise<void> {
    await this.run(async () => this.overview.set(await this.api.adminDiscord(this.query, this.failedOnly)));
  }

  async retry(post: AdminDiscordPostDto): Promise<void> {
    await this.run(async () => {
      await this.api.retryDiscordPost(post.id!);
      this.overview.set(await this.api.adminDiscord(this.query, this.failedOnly));
    });
  }

  private async run(work: () => Promise<void>): Promise<void> {
    this.busy.set(true);
    this.problem.set(null);
    try {
      await work();
    } catch (e) {
      this.problem.set(errorMessage(e));
    } finally {
      this.busy.set(false);
    }
  }
}
