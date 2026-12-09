import { ChangeDetectionStrategy, Component, OnInit, computed, inject, signal } from '@angular/core';
import { DatePipe } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { AdminPlayerDto, AdminPlayerFilter, AdminPlayerListDto } from '../api/models';
import { ApiService, errorMessage } from '../core/api.service';
import { Loading, Skeleton, SkeletonRegion } from '../shared/skeleton';

const filters: { value: AdminPlayerFilter; label: string }[] = [
  { value: 'Accounts', label: 'Accounts' },
  { value: 'Admins', label: 'Admins' },
  { value: 'Guests', label: 'Guests' },
  { value: 'All', label: 'Everyone' },
];

/** Find players, make accounts admins or take it away, and delete players with all their data. */
@Component({
  selector: 'app-admin-players',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [DatePipe, FormsModule, Loading, Skeleton, SkeletonRegion],
  template: `
    <form class="bar" (ngSubmit)="search()">
      <label for="player-search" class="visually-hidden">Name or player ID</label>
      <input id="player-search" name="q" [(ngModel)]="query" [disabled]="loading() && !list()" placeholder="Name or player ID" />
      <label for="player-filter" class="visually-hidden">Show</label>
      <select
        id="player-filter"
        name="filter"
        [(ngModel)]="filter"
        [disabled]="loading()"
        (ngModelChange)="search()">
        @for (f of filters; track f.value) {
          <option [value]="f.value">{{ f.label }}</option>
        }
      </select>
      <button type="submit" [disabled]="loading()">Search</button>
    </form>
    @if (message()) {
      <p class="message" role="status">{{ message() }}</p>
    }
    @if (problem()) {
      <p class="problem" role="alert">{{ problem() }}</p>
    }

    @if (list(); as l) {
      <p class="note">{{ l.total }} {{ l.total === 1 ? 'player' : 'players' }}, most recently seen first.</p>
      <div class="scroll" [appLoading]="loading()">
        <table>
          <thead>
            <tr>
              <th scope="col">Player</th>
              <th scope="col">Sign-in</th>
              <th scope="col">Last seen</th>
              <th scope="col">Joined</th>
              <th scope="col" class="num">Grids</th>
              <th scope="col"><span class="visually-hidden">Actions</span></th>
            </tr>
          </thead>
          <tbody>
            @for (p of l.players; track p.id) {
              <tr>
                <td>
                  <strong>{{ p.displayName ?? 'Guest' }}</strong>
                  @if (p.isAdmin) { <span class="tag">admin</span> }
                  @if (p.isMe) { <span class="tag">you</span> }
                  <br /><code class="id" [title]="p.id">{{ p.id?.slice(0, 8) }}</code>
                </td>
                <td>{{ signIn(p) }}</td>
                <td class="date">{{ p.lastSeenAt | date: 'mediumDate' }}</td>
                <td class="date">{{ p.createdAt | date: 'mediumDate' }}</td>
                <td class="num">{{ p.gridsFinished }}/{{ p.gridsPlayed }}</td>
                <td class="actions">
                  @if (confirmingDelete() === p.id) {
                    <button type="button" class="danger" (click)="remove(p)" [disabled]="busy()">Delete everything</button>
                    <button type="button" (click)="confirmingDelete.set(null)">Cancel</button>
                  } @else {
                    @if (p.hasAccount && !p.isMe) {
                      <button type="button" (click)="setAdmin(p, !p.isAdmin)" [disabled]="busy()">
                        {{ p.isAdmin ? 'Remove admin' : 'Make admin' }}
                      </button>
                    }
                    @if (!p.isMe) {
                      <button type="button" (click)="confirmingDelete.set(p.id!)" [disabled]="busy()">Delete</button>
                    }
                  }
                </td>
              </tr>
            } @empty {
              <tr><td colspan="6">Nobody matches.</td></tr>
            }
          </tbody>
        </table>
      </div>
      @if (pages() > 1) {
        <div class="bar">
          <button type="button" (click)="go(page() - 1)" [disabled]="loading() || page() <= 1">← Previous</button>
          <span class="note">Page {{ page() }} of {{ pages() }}</span>
          <button type="button" (click)="go(page() + 1)" [disabled]="loading() || page() >= pages()">Next →</button>
        </div>
      }
    } @else if (!problem()) {
      <app-skeleton-region label="Loading players…">
        <p class="note"><app-skeleton width="16em" /></p>
        <table>
          <thead>
            <tr>
              <th scope="col">Player</th>
              <th scope="col">Sign-in</th>
              <th scope="col">Last seen</th>
              <th scope="col">Joined</th>
              <th scope="col" class="num">Grids</th>
              <th scope="col"></th>
            </tr>
          </thead>
          <tbody>
            @for (width of dummyNames; track $index) {
              <tr>
                <td><app-skeleton [width]="width" /><br /><app-skeleton width="4em" height="0.7em" /></td>
                <td><app-skeleton width="5em" /></td>
                <td><app-skeleton width="5.5em" /></td>
                <td><app-skeleton width="5.5em" /></td>
                <td class="num"><app-skeleton width="2em" /></td>
                <td class="actions"><app-skeleton shape="block" width="4.5em" height="1.6em" /></td>
              </tr>
            }
          </tbody>
        </table>
      </app-skeleton-region>
    }
  `,
  styles: `
    .bar { display: flex; gap: 0.5rem; align-items: center; flex-wrap: wrap; margin: 0.5rem 0; }
    input, select { font: inherit; padding: 0.3rem 0.5rem; border: 1px solid var(--fg); background: var(--bg); }
    input { min-width: 14rem; }
    button { font: inherit; padding: 0.25rem 0.6rem; border: 1px solid var(--fg); background: var(--bg); cursor: pointer; }
    button:disabled { opacity: 0.5; cursor: default; }
    button.danger { background: var(--fg); color: var(--bg); }
    .scroll { overflow-x: auto; }
    table { border-collapse: collapse; width: 100%; font-size: 0.9rem; }
    th, td { border-bottom: 1px solid var(--line); padding: 0.35rem 0.5rem; text-align: left; vertical-align: top; }
    .num, .date { white-space: nowrap; }
    .num { text-align: right; }
    .actions { white-space: nowrap; }
    .actions button + button { margin-left: 0.35rem; }
    .tag { font-size: 0.75rem; border: 1px solid var(--fg); padding: 0 0.3rem; margin-left: 0.35rem; }
    .id { font-size: 0.7rem; color: var(--muted); }
    .note { font-size: 0.85rem; color: var(--muted); }
    .message { border: 1px solid var(--fg); padding: 0.5rem; }
    .problem { border: 2px solid var(--danger); padding: 0.5rem; }
    .visually-hidden { position: absolute; width: 1px; height: 1px; overflow: hidden; clip: rect(0 0 0 0); }
  `,
})
export class AdminPlayers implements OnInit {
  private readonly api = inject(ApiService);
  static readonly pageSize = 25;

  readonly filters = filters;
  query = '';
  filter: AdminPlayerFilter = 'Accounts';
  readonly page = signal(1);
  readonly list = signal<AdminPlayerListDto | null>(null);
  readonly pages = computed(() => Math.ceil((this.list()?.total ?? 0) / AdminPlayers.pageSize));
  readonly busy = signal(false);
  /** True while a page of players loads; the list shown meanwhile can't be used. */
  readonly loading = signal(false);
  readonly dummyNames = ['7em', '5em', '8em', '6em', '4.5em', '7.5em'];
  readonly confirmingDelete = signal<string | null>(null);
  readonly message = signal<string | null>(null);
  readonly problem = signal<string | null>(null);

  ngOnInit(): Promise<void> {
    return this.load();
  }

  signIn(p: AdminPlayerDto): string {
    if (!p.hasAccount) return 'Guest (cookie)';
    const ways = [...(p.passkeys ? [p.passkeys === 1 ? 'passkey' : `${p.passkeys} passkeys`] : []), ...(p.logins ?? [])];
    if (p.discordUsername) ways.push(`Discord: ${p.discordUsername}`);
    return ways.join(', ') || 'Account';
  }

  search(): Promise<void> {
    this.page.set(1);
    this.message.set(null);
    return this.load();
  }

  go(page: number): Promise<void> {
    this.page.set(page);
    return this.load();
  }

  setAdmin(p: AdminPlayerDto, isAdmin: boolean): Promise<void> {
    return this.run(async () => {
      await this.api.setAdmin(p.id!, isAdmin);
      this.message.set(
        isAdmin ? `${p.displayName} is now an admin.` : `${p.displayName} is no longer an admin.`,
      );
    });
  }

  remove(p: AdminPlayerDto): Promise<void> {
    return this.run(async () => {
      await this.api.deletePlayer(p.id!);
      this.message.set(`Deleted ${p.displayName ?? 'the guest'} and all their data.`);
    });
  }

  private async load(): Promise<void> {
    this.problem.set(null);
    this.loading.set(true);
    try {
      this.list.set(await this.api.adminPlayers(this.query.trim(), this.filter, this.page(), AdminPlayers.pageSize));
    } catch (e) {
      this.problem.set(errorMessage(e));
    } finally {
      this.loading.set(false);
    }
  }

  private async run(action: () => Promise<void>): Promise<void> {
    this.busy.set(true);
    this.message.set(null);
    this.problem.set(null);
    try {
      await action();
      this.confirmingDelete.set(null);
      await this.load();
    } catch (e) {
      this.problem.set(errorMessage(e));
    } finally {
      this.busy.set(false);
    }
  }
}
