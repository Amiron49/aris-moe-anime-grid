import { ChangeDetectionStrategy, Component, OnInit, inject, signal } from '@angular/core';
import { DatePipe, DecimalPipe } from '@angular/common';
import { AdminStatsDto } from '../api/models';
import { ApiService, errorMessage } from '../core/api.service';
import { Skeleton, SkeletonRegion } from '../shared/skeleton';
import { AdminScoreRecalculation } from './admin-score-recalculation';

/** Instance totals and how the last two weeks of daily grids were played. */
@Component({
  selector: 'app-admin-overview',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [DatePipe, DecimalPipe, Skeleton, SkeletonRegion, AdminScoreRecalculation],
  template: `
    @if (stats(); as s) {
      <p class="version">Running version <strong>{{ version() ?? '…' }}</strong></p>

      <section>
        <h3>Players</h3>
        <dl class="tiles">
          <div><dt>Players</dt><dd>{{ s.players | number }}</dd></div>
          <div><dt>Accounts</dt><dd>{{ s.accounts | number }}</dd></div>
          <div><dt>Guests</dt><dd>{{ s.guests | number }}</dd></div>
          <div><dt>Admins</dt><dd>{{ s.admins | number }}</dd></div>
          <div><dt>Active, 7 days</dt><dd>{{ s.active7Days | number }}</dd></div>
          <div><dt>Active, 30 days</dt><dd>{{ s.active30Days | number }}</dd></div>
          <div><dt>New players, 7 days</dt><dd>{{ s.newPlayers7Days | number }}</dd></div>
          <div><dt>New accounts, 7 days</dt><dd>{{ s.newAccounts7Days | number }}</dd></div>
        </dl>
      </section>

      <section>
        <h3>Games</h3>
        <dl class="tiles">
          <div><dt>Grids played</dt><dd>{{ s.gridsPlayed | number }}</dd></div>
          <div><dt>Grids finished</dt><dd>{{ s.gridsFinished | number }}</dd></div>
          <div><dt>Guesses</dt><dd>{{ s.guesses | number }}</dd></div>
          <div><dt>Anime loaded</dt><dd>{{ s.animeCount | number }}</dd></div>
          <div [class.warn]="daysAhead(s) < 2">
            <dt>Puzzles scheduled until</dt>
            <dd>{{ s.scheduledUntil ? (s.scheduledUntil.toString() | date: 'mediumDate') : 'nothing' }}</dd>
          </div>
        </dl>
      </section>

      <section>
        <h3>Discord</h3>
        <dl class="tiles">
          <div><dt>Linked users</dt><dd>{{ s.discordLinks | number }}</dd></div>
          <div><dt>Servers with a channel</dt><dd>{{ s.discordServers | number }}</dd></div>
          <div><dt>Posts waiting</dt><dd>{{ s.discordPending | number }}</dd></div>
          <div [class.warn]="(s.discordFailed ?? 0) > 0"><dt>Failed posts, 7 days</dt><dd>{{ s.discordFailed | number }}</dd></div>
        </dl>
      </section>

      <section>
        <h3>Daily puzzles, last 14 days</h3>
        @if (s.days?.length) {
          <table>
            <thead>
              <tr>
                <th scope="col">Date</th>
                <th scope="col" class="num">Players</th>
                <th scope="col" class="num">Finished</th>
                <th scope="col" class="num">Gave up</th>
                <th scope="col" class="num">Avg score</th>
                <th scope="col" class="num">Avg guesses</th>
              </tr>
            </thead>
            <tbody>
              @for (d of s.days; track d.date?.toString()) {
                <tr>
                  <td>{{ d.date?.toString() | date: 'EEE, MMM d' }}</td>
                  <td class="num">{{ d.stats?.players }}</td>
                  <td class="num">{{ d.stats?.finished }}</td>
                  <td class="num">{{ d.stats?.gaveUp }}</td>
                  <td class="num">{{ d.stats?.averageScore ?? '–' }}</td>
                  <td class="num">{{ d.stats?.averageGuesses ?? '–' }}</td>
                </tr>
              }
            </tbody>
          </table>
          <p class="note">Averages count finished grids where the player didn't give up.</p>
        } @else {
          <p class="note">No daily puzzles yet.</p>
        }
      </section>

      <app-admin-score-recalculation />
    } @else if (problem()) {
      <p role="alert">{{ problem() }}</p>
    } @else {
      <app-skeleton-region label="Loading the overview…">
        <p class="version"><app-skeleton width="14em" /></p>
        @for (section of dummySections; track section.title) {
          <section>
            <h3>{{ section.title }}</h3>
            <dl class="tiles">
              @for (name of section.tiles; track name) {
                <div><dt>{{ name }}</dt><dd><app-skeleton width="3em" height="1.1em" /></dd></div>
              }
            </dl>
          </section>
        }
        <section>
          <h3>Daily puzzles, last 14 days</h3>
          <table>
            <thead>
              <tr>
                <th scope="col">Date</th>
                <th scope="col" class="num">Players</th>
                <th scope="col" class="num">Finished</th>
                <th scope="col" class="num">Gave up</th>
                <th scope="col" class="num">Avg score</th>
                <th scope="col" class="num">Avg guesses</th>
              </tr>
            </thead>
            <tbody>
              @for (row of [1, 2, 3, 4, 5, 6, 7]; track row) {
                <tr>
                  <td><app-skeleton width="6em" /></td>
                  @for (column of [1, 2, 3, 4, 5]; track column) {
                    <td class="num"><app-skeleton width="2em" /></td>
                  }
                </tr>
              }
            </tbody>
          </table>
        </section>
      </app-skeleton-region>
    }
  `,
  styles: `
    section { margin-bottom: 1.5rem; }
    h3 { font-size: 1rem; margin: 0 0 0.5rem; }
    .tiles { display: grid; grid-template-columns: repeat(auto-fill, minmax(9.5rem, 1fr)); gap: 0.5rem; margin: 0; }
    .tiles div { border: 1px solid var(--fg); padding: 0.5rem 0.6rem; }
    .tiles div.warn { border: 2px solid var(--danger); }
    dt { font-size: 0.8rem; color: var(--muted); }
    dd { margin: 0.15rem 0 0; font-size: 1.35rem; font-weight: 600; }
    table { border-collapse: collapse; width: 100%; max-width: 44rem; }
    th, td { border-bottom: 1px solid var(--line); padding: 0.3rem 0.5rem; text-align: left; }
    .num { text-align: right; }
    .note { font-size: 0.85rem; color: var(--muted); }
  `,
})
export class AdminOverview implements OnInit {
  private readonly api = inject(ApiService);

  readonly stats = signal<AdminStatsDto | null>(null);
  readonly problem = signal<string | null>(null);
  readonly version = signal<string | null>(null);
  /** The tiles' names, drawn while the numbers load. */
  readonly dummySections = [
    { title: 'Players', tiles: ['Players', 'Accounts', 'Guests', 'Admins', 'Active, 7 days', 'Active, 30 days',
      'New players, 7 days', 'New accounts, 7 days'] },
    { title: 'Games', tiles: ['Grids played', 'Grids finished', 'Guesses', 'Anime loaded', 'Puzzles scheduled until'] },
    { title: 'Discord', tiles: ['Linked users', 'Servers with a channel', 'Posts waiting', 'Failed posts, 7 days'] },
  ];

  async ngOnInit(): Promise<void> {
    this.api.version?.().then((v) => this.version.set(v), () => undefined);
    try {
      this.stats.set(await this.api.adminStats());
    } catch (e) {
      this.problem.set(errorMessage(e));
    }
  }

  /** Days from today to the last scheduled puzzle; negative when nothing is scheduled. */
  daysAhead(s: AdminStatsDto): number {
    if (!s.scheduledUntil || !s.today) return -1;
    return (Date.parse(s.scheduledUntil.toString()) - Date.parse(s.today.toString())) / 86_400_000;
  }
}
