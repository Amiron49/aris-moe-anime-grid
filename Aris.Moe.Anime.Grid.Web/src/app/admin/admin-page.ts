import { ChangeDetectionStrategy, Component, OnInit, computed, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { AccountStore } from '../core/account.store';
import { ApiService, errorMessage } from '../core/api.service';
import { Skeleton, SkeletonRegion } from '../shared/skeleton';

/**
 * The admin area: tabs for the overview, puzzles, anime, players and the live server dashboard. An account that isn't an admin yet can claim the role
 * with the server's admin key, which is how the first admin gets in.
 */
@Component({
  selector: 'app-admin-page',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [FormsModule, RouterLink, RouterLinkActive, RouterOutlet, Skeleton, SkeletonRegion],
  template: `
    <h2>Admin</h2>
    @if (account(); as a) {
      @if (a.isAdmin) {
        <nav class="tabs" aria-label="Admin">
          <a routerLink="/admin" routerLinkActive="active" [routerLinkActiveOptions]="{ exact: true }">Overview</a>
          <a routerLink="/admin/puzzles" routerLinkActive="active">Puzzles</a>
          <a routerLink="/admin/special" routerLinkActive="active">Special grids</a>
          <a routerLink="/admin/anime" routerLinkActive="active">Anime</a>
          <a routerLink="/admin/players" routerLinkActive="active">Players</a>
          <a routerLink="/admin/nerfs" routerLinkActive="active">Nerfs</a>
          <a routerLink="/admin/discord" routerLinkActive="active">Discord</a>
          <a routerLink="/admin/server" routerLinkActive="active">Server</a>
        </nav>
        <router-outlet />
      } @else if (a.signedIn) {
        <p>
          You're signed in as <strong>{{ a.displayName }}</strong>, which isn't an admin. To make this account an admin,
          enter the admin key from the server's settings (<code>Admin__ApiKey</code>).
        </p>
        <form (ngSubmit)="claim()" class="row">
          <label for="admin-key" class="visually-hidden">Admin key</label>
          <input id="admin-key" name="key" type="password" [(ngModel)]="key" autocomplete="off" placeholder="Admin key" />
          <button type="submit" [disabled]="busy() || !key">Make me an admin</button>
        </form>
        @if (problem()) {
          <p class="problem" role="alert">{{ problem() }}</p>
        }
      } @else {
        <p>The admin area is for admin accounts. <a routerLink="/signin">Sign in</a> first.</p>
      }
    } @else {
      <app-skeleton-region label="Loading your account…">
        <nav class="tabs">
          @for (tab of ['Overview', 'Puzzles', 'Special grids', 'Anime', 'Players', 'Nerfs', 'Discord', 'Server']; track tab) {
            <a>{{ tab }}</a>
          }
        </nav>
        <app-skeleton shape="block" height="12rem" />
      </app-skeleton-region>
    }
  `,
  styles: `
    .tabs { display: flex; gap: 0.25rem; border-bottom: 1px solid var(--fg); margin-bottom: 1rem; flex-wrap: wrap; }
    .tabs a { padding: 0.35rem 0.75rem; text-decoration: none; color: inherit; border: 1px solid transparent;
      border-bottom: none; margin-bottom: -1px; }
    .tabs a.active { border-color: var(--fg); background: var(--bg); font-weight: 600; }
    .row { display: flex; gap: 0.5rem; flex-wrap: wrap; }
    input { font: inherit; padding: 0.35rem 0.5rem; border: 1px solid var(--fg); min-width: 14rem; }
    button { font: inherit; padding: 0.35rem 0.75rem; border: 1px solid var(--fg); background: var(--bg); cursor: pointer; }
    button:disabled { opacity: 0.5; cursor: default; }
    .problem { border: 2px solid var(--danger); padding: 0.5rem; }
    .visually-hidden { position: absolute; width: 1px; height: 1px; overflow: hidden; clip: rect(0 0 0 0); }
  `,
})
export class AdminPage implements OnInit {
  private readonly api = inject(ApiService);
  private readonly store = inject(AccountStore);

  readonly account = computed(() => this.store.account());
  readonly busy = signal(false);
  readonly problem = signal<string | null>(null);
  key = '';

  ngOnInit(): void {
    if (!this.store.account()) void this.store.refresh();
  }

  async claim(): Promise<void> {
    this.busy.set(true);
    this.problem.set(null);
    try {
      this.store.set(await this.api.claimAdmin(this.key));
      this.key = '';
    } catch (e) {
      this.problem.set(errorMessage(e));
    } finally {
      this.busy.set(false);
    }
  }
}
