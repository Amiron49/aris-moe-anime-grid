import { ChangeDetectionStrategy, Component, OnInit, PendingTasks, computed, inject, signal } from '@angular/core';
import { DatePipe } from '@angular/common';
import { AdminDailyPreviewDto, AdminGridDraftDto } from '../api/models';
import { ApiService, errorMessage } from '../core/api.service';
import { Loading, Skeleton, SkeletonRegion } from '../shared/skeleton';
import { GridClues, GridDraftEditor } from './grid-draft-editor';

const windowDays = 14;

/** yyyy-mm-dd plus some days. */
export function addDays(date: string, days: number): string {
  const d = new Date(date + 'T00:00:00Z');
  d.setUTCDate(d.getUTCDate() + days);
  return d.toISOString().slice(0, 10);
}

function difficultyNote(puzzle: AdminDailyPreviewDto | undefined): string {
  return puzzle?.difficulty != null ? ` (difficulty ${puzzle.difficulty}/100)` : '';
}

interface PuzzleDay {
  date: string;
  puzzle: AdminDailyPreviewDto | null;
}

/**
 * The daily grids of two weeks: what each asks, how many anime fit each cell, how it was played. Generating or
 * rerolling a day opens a preview first; only confirming it changes the day.
 */
@Component({
  selector: 'app-admin-puzzles',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [DatePipe, GridClues, GridDraftEditor, Loading, Skeleton, SkeletonRegion],
  template: `
    <section class="cutoff">
      <h3>Launch cutoff</h3>
      <p class="note">
        Grids before this date are hidden from players: play, archive, leaderboards, stats, streaks and share links.
        Nothing is deleted, so moving the date back brings them back. The cutoff day itself is visible.
      </p>
      <div class="bar">
        <label>
          First visible day
          <input #cutoffInput type="date" [value]="cutoff() ?? ''" [disabled]="locked()" />
        </label>
        <button type="button" (click)="saveCutoff(cutoffInput.value || null)" [disabled]="locked()">Save</button>
        @if (cutoff()) {
          <button type="button" (click)="saveCutoff(null)" [disabled]="locked()">Show every day</button>
        }
        <span class="note">
          @if (!ready() && !problem()) {
            <app-skeleton width="14em" />
          } @else if (cutoff(); as c) {
            Players see {{ c | date: 'mediumDate' }} and later.
          } @else {
            No cutoff: every day is visible.
          }
        </span>
      </div>
      @if (cutoff() && cutoff()! > today()) {
        <p class="problem">The cutoff is after today, so players can't play today's grid.</p>
      }
    </section>

    <div class="bar">
      <button type="button" (click)="shift(-windowDays)" [disabled]="!from() || loading()">← Earlier</button>
      <button type="button" (click)="toToday()" [disabled]="!from() || loading()">Today</button>
      <button type="button" (click)="shift(windowDays)" [disabled]="!from() || loading()">Later →</button>
      @if (from(); as f) {
        <span class="note">{{ f | date: 'mediumDate' }} to {{ to() | date: 'mediumDate' }}</span>
      }
    </div>
    @if (message()) {
      <p class="message" role="status">{{ message() }}</p>
    }
    @if (problem()) {
      <p class="problem" role="alert">{{ problem() }}</p>
    }

    @for (day of days(); track day.date) {
      <article [class.today]="day.date === today()" [class.hidden]="isHidden(day.date)" [appLoading]="loading()">
        <header>
          <h3>
            {{ day.date | date: 'EEEE, MMM d, y' }}
            @if (day.date === today()) { <span class="tag">today</span> }
            @if (isHidden(day.date)) { <span class="tag">hidden from players</span> }
          </h3>
          @if (day.puzzle; as p) {
            <span class="note">
              {{ p.stats?.players }} played · {{ p.stats?.finished }} finished · {{ p.stats?.gaveUp }} gave up
              @if (p.stats?.averageScore != null) { · avg score {{ p.stats?.averageScore }} }
              @if (p.difficulty != null) { · difficulty {{ p.difficulty }}/100 }
            </span>
          }
        </header>

        @if (day.puzzle; as p) {
          <app-grid-clues [grid]="p" />
          <p class="note">Numbers are how many anime fit each cell; hover for its difficulty.</p>
          @if (editing() === day.date) {
            <app-grid-draft-editor [date]="day.date" [working]="busy()" [danger]="!!p.hasBeenPlayed"
              [confirmLabel]="p.hasBeenPlayed ? 'Void ' + plays(p) + (plays(p) === 1 ? ' play' : ' plays') + ' and use this' : 'Use this instead'"
              (confirmed)="replace(day.date, $event, !!p.hasBeenPlayed)" (cancelled)="editing.set(null)">
              @if (p.hasBeenPlayed) {
                <div class="warning" role="alert">
                  <p>
                    <strong>{{ plays(p) }} {{ plays(p) === 1 ? 'player has' : 'players have' }} played this grid</strong>
                    ({{ p.stats?.finished ?? 0 }} finished).
                  </p>
                  <p>
                    Replacing it voids those plays: they drop out of stats, streaks, leaderboards and share links, and
                    everyone gets the new grid fresh. The old plays stay in the database but can't be restored from here.
                  </p>
                </div>
              }
            </app-grid-draft-editor>
          } @else {
            <button type="button" (click)="edit(day.date)" [disabled]="busy()">Reroll…</button>
            @if (p.hasBeenPlayed) {
              <span class="note">Already played; rerolling voids those plays.</span>
            }
          }
        } @else {
          <p class="note">No grid scheduled.</p>
          @if (day.date >= today()) {
            @if (editing() === day.date) {
              <app-grid-draft-editor [date]="day.date" [working]="busy()" confirmLabel="Use for this day"
                (confirmed)="generate(day.date, $event)" (cancelled)="editing.set(null)" />
            } @else {
              <button type="button" (click)="edit(day.date)" [disabled]="busy()">Generate…</button>
            }
          }
        }
      </article>
    } @empty {
      @if (!problem()) {
        <app-skeleton-region label="Loading puzzles…">
          @for (day of [1, 2, 3]; track day) {
            <article>
              <header>
                <h3><app-skeleton width="13em" /></h3>
                <span class="note"><app-skeleton width="16em" /></span>
              </header>
              <table class="grid">
                <thead>
                  <tr>
                    <th></th>
                    @for (c of [1, 2, 3]; track c) {
                      <th scope="col"><app-skeleton width="5em" /></th>
                    }
                  </tr>
                </thead>
                <tbody>
                  @for (r of [1, 2, 3]; track r) {
                    <tr>
                      <th scope="row"><app-skeleton width="6em" /></th>
                      @for (c of [1, 2, 3]; track c) {
                        <td><app-skeleton width="1.5em" /></td>
                      }
                    </tr>
                  }
                </tbody>
              </table>
              <button type="button" disabled>Replace</button>
            </article>
          }
        </app-skeleton-region>
      }
    }
  `,
  styles: `
    .bar { display: flex; gap: 0.5rem; align-items: center; flex-wrap: wrap; margin-bottom: 1rem; }
    button { font: inherit; padding: 0.3rem 0.75rem; border: 1px solid var(--fg); background: var(--bg); cursor: pointer;
      margin-right: 0.35rem; }
    button:disabled { opacity: 0.5; cursor: default; }
    button.danger { background: var(--fg); color: var(--bg); }
    article { border: 1px solid var(--fg); padding: 0.75rem; margin-bottom: 0.75rem; }
    article.today { border-width: 3px; }
    article.hidden { border-style: dashed; opacity: 0.75; }
    .cutoff { border: 1px solid var(--fg); padding: 0.75rem; margin-bottom: 1rem; }
    .cutoff label { display: flex; gap: 0.5rem; align-items: center; }
    .cutoff input { font: inherit; padding: 0.2rem 0.4rem; }
    .warning { border: 2px solid var(--danger); padding: 0 0.75rem; margin: 0.5rem 0; }
    header { display: flex; justify-content: space-between; flex-wrap: wrap; gap: 0.25rem 1rem; align-items: baseline; }
    h3 { font-size: 1rem; margin: 0 0 0.5rem; }
    .tag { font-size: 0.75rem; border: 1px solid var(--fg); padding: 0 0.3rem; margin-left: 0.35rem; font-weight: normal; }
    .note { font-size: 0.85rem; color: var(--muted); }
    .message { border: 1px solid var(--fg); padding: 0.5rem; }
    .problem { border: 2px solid var(--danger); padding: 0.5rem; }
  `,
})
export class AdminPuzzles implements OnInit {
  private readonly api = inject(ApiService);
  private readonly pendingTasks = inject(PendingTasks);

  readonly windowDays = windowDays;
  readonly today = signal('');
  readonly from = signal('');
  readonly to = computed(() => (this.from() ? addDays(this.from(), windowDays - 1) : ''));
  readonly days = signal<PuzzleDay[]>([]);
  readonly busy = signal(false);
  /** False until today and the cutoff are known; the cutoff editor waits for it. */
  readonly ready = signal(false);
  /** True while the days of the window load. */
  readonly loading = signal(false);
  readonly locked = computed(() => this.busy() || !this.ready());
  /** The day whose new grid is being previewed. */
  readonly editing = signal<string | null>(null);
  /** First visible day (yyyy-mm-dd), or null when every day is visible. */
  readonly cutoff = signal<string | null>(null);
  readonly message = signal<string | null>(null);
  readonly problem = signal<string | null>(null);

  async ngOnInit(): Promise<void> {
    // A pending task, so the app counts as busy (and tests wait) until the first load is done.
    const done = this.pendingTasks.add();
    try {
      await this.init();
    } finally {
      done();
    }
  }

  private async init(): Promise<void> {
    try {
      // The puzzle day can differ from the browser's; the server knows which day is today.
      const [stats, cutoff] = await Promise.all([this.api.adminStats(), this.api.launchCutoff()]);
      this.today.set(stats.today?.toString() ?? new Date().toISOString().slice(0, 10));
      this.cutoff.set(cutoff);
      this.ready.set(true);
      await this.toToday();
    } catch (e) {
      this.problem.set(errorMessage(e));
    }
  }

  /** Whether players can't see this day because it is before the launch cutoff. */
  isHidden(date: string): boolean {
    const cutoff = this.cutoff();
    return cutoff != null && date < cutoff;
  }

  plays(p: AdminDailyPreviewDto): number {
    return p.stats?.players ?? 0;
  }

  saveCutoff(date: string | null): Promise<void> {
    return this.run(async () => {
      const saved = await this.api.setLaunchCutoff(date);
      this.cutoff.set(saved);
      this.message.set(saved ? `Players now see ${saved} and later.` : 'Every day is visible to players again.');
    });
  }

  toToday(): Promise<void> {
    // A few past days for context, the rest ahead.
    this.from.set(addDays(this.today(), -3));
    return this.load();
  }

  shift(days: number): Promise<void> {
    this.from.set(addDays(this.from(), days));
    return this.load();
  }

  /** Opens the preview editor for a day. */
  edit(date: string): void {
    this.message.set(null);
    this.problem.set(null);
    this.editing.set(date);
  }

  /** Makes the previewed draft the grid of an empty day. */
  generate(date: string, draft: AdminGridDraftDto): Promise<void> {
    return this.run(async () => {
      const puzzle = await this.api.generatePuzzle(date, draft.draftId ?? '');
      this.message.set(`Generated the grid for ${date}${difficultyNote(puzzle)}.`);
    });
  }

  /** Replaces a day's grid with the previewed draft; force voids the plays of a played grid. */
  replace(date: string, draft: AdminGridDraftDto, force = false): Promise<void> {
    return this.run(async () => {
      const puzzle = await this.api.replacePuzzle(date, draft.draftId ?? '', force);
      const voided = force ? ' and voided its plays' : '';
      this.message.set(`Replaced the grid for ${date}${difficultyNote(puzzle)}${voided}.`);
    });
  }

  private async load(): Promise<void> {
    this.problem.set(null);
    this.loading.set(true);
    try {
      const puzzles = await this.api.adminPuzzles(this.from(), this.to());
      const byDate = new Map(puzzles.map((p) => [p.date?.toString() ?? '', p]));
      this.days.set(
        Array.from({ length: windowDays }, (_, i) => {
          const date = addDays(this.from(), i);
          return { date, puzzle: byDate.get(date) ?? null };
        }),
      );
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
      this.editing.set(null);
      await this.load();
    } catch (e) {
      this.problem.set(errorMessage(e));
    } finally {
      this.busy.set(false);
    }
  }
}
