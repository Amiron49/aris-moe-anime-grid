import { ChangeDetectionStrategy, Component, OnInit, computed, inject, signal } from '@angular/core';
import { DatePipe } from '@angular/common';
import { AdminDailyPreviewDto } from '../api/models';
import { ApiService, errorMessage } from '../core/api.service';

const windowDays = 14;

/** yyyy-mm-dd plus some days. */
export function addDays(date: string, days: number): string {
  const d = new Date(date + 'T00:00:00Z');
  d.setUTCDate(d.getUTCDate() + days);
  return d.toISOString().slice(0, 10);
}

interface PuzzleDay {
  date: string;
  puzzle: AdminDailyPreviewDto | null;
}

/** The daily grids of two weeks: what each asks, how many anime fit each cell, how it was played. */
@Component({
  selector: 'app-admin-puzzles',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [DatePipe],
  template: `
    <div class="bar">
      <button type="button" (click)="shift(-windowDays)" [disabled]="!from()">← Earlier</button>
      <button type="button" (click)="toToday()" [disabled]="!from()">Today</button>
      <button type="button" (click)="shift(windowDays)" [disabled]="!from()">Later →</button>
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
      <article [class.today]="day.date === today()">
        <header>
          <h3>
            {{ day.date | date: 'EEEE, MMM d, y' }}
            @if (day.date === today()) { <span class="tag">today</span> }
          </h3>
          @if (day.puzzle; as p) {
            <span class="note">
              {{ p.stats?.players }} played · {{ p.stats?.finished }} finished · {{ p.stats?.gaveUp }} gave up
              @if (p.stats?.averageScore != null) { · avg score {{ p.stats?.averageScore }} }
            </span>
          }
        </header>

        @if (day.puzzle; as p) {
          <table class="grid">
            <thead>
              <tr>
                <th></th>
                @for (c of p.columns; track $index) {
                  <th scope="col" [title]="c.description ?? ''">{{ c.label }}</th>
                }
              </tr>
            </thead>
            <tbody>
              @for (r of p.rows; track $index; let row = $index) {
                <tr>
                  <th scope="row" [title]="r.description ?? ''">{{ r.label }}</th>
                  @for (c of p.columns; track $index; let column = $index) {
                    <td [class.thin]="matches(p, row, column) < 10">{{ matches(p, row, column) }}</td>
                  }
                </tr>
              }
            </tbody>
          </table>
          <p class="note">Numbers are how many anime fit each cell.</p>
          @if (confirming() === day.date) {
            <p>Replace this grid with a newly generated one?</p>
            <button type="button" class="danger" (click)="replace(day.date)" [disabled]="busy()">Yes, replace it</button>
            <button type="button" (click)="confirming.set(null)">Cancel</button>
          } @else if (p.hasBeenPlayed) {
            <p class="note">Already played, so it can't be replaced.</p>
          } @else {
            <button type="button" (click)="confirming.set(day.date)" [disabled]="busy()">Replace</button>
          }
        } @else {
          <p class="note">No grid scheduled.</p>
          @if (day.date >= today()) {
            <button type="button" (click)="generate(day.date)" [disabled]="busy()">Generate</button>
          }
        }
      </article>
    } @empty {
      @if (!problem()) {
        <p>Loading…</p>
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
    header { display: flex; justify-content: space-between; flex-wrap: wrap; gap: 0.25rem 1rem; align-items: baseline; }
    h3 { font-size: 1rem; margin: 0 0 0.5rem; }
    .tag { font-size: 0.75rem; border: 1px solid var(--fg); padding: 0 0.3rem; margin-left: 0.35rem; font-weight: normal; }
    .grid { border-collapse: collapse; margin: 0.25rem 0; font-size: 0.85rem; }
    .grid th, .grid td { border: 1px solid var(--line); padding: 0.3rem 0.45rem; }
    .grid thead th { vertical-align: bottom; max-width: 9rem; }
    .grid tbody th { text-align: left; max-width: 11rem; font-weight: normal; }
    .grid td { text-align: center; min-width: 3rem; font-variant-numeric: tabular-nums; }
    .grid td.thin { background: var(--danger-bg); }
    .note { font-size: 0.85rem; color: var(--muted); }
    .message { border: 1px solid var(--fg); padding: 0.5rem; }
    .problem { border: 2px solid var(--danger); padding: 0.5rem; }
  `,
})
export class AdminPuzzles implements OnInit {
  private readonly api = inject(ApiService);

  readonly windowDays = windowDays;
  readonly today = signal('');
  readonly from = signal('');
  readonly to = computed(() => (this.from() ? addDays(this.from(), windowDays - 1) : ''));
  readonly days = signal<PuzzleDay[]>([]);
  readonly busy = signal(false);
  readonly confirming = signal<string | null>(null);
  readonly message = signal<string | null>(null);
  readonly problem = signal<string | null>(null);

  async ngOnInit(): Promise<void> {
    try {
      // The puzzle day can differ from the browser's; the server knows which day is today.
      const stats = await this.api.adminStats();
      this.today.set(stats.today?.toString() ?? new Date().toISOString().slice(0, 10));
      await this.toToday();
    } catch (e) {
      this.problem.set(errorMessage(e));
    }
  }

  matches(p: AdminDailyPreviewDto, row: number, column: number): number {
    const size = p.columns?.length ?? 0;
    return p.cells?.find((c) => c.index === row * size + column)?.possibleMatches ?? 0;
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

  generate(date: string): Promise<void> {
    return this.run(async () => {
      await this.api.generatePuzzle(date);
      this.message.set(`Generated the grid for ${date}.`);
    });
  }

  replace(date: string): Promise<void> {
    return this.run(async () => {
      await this.api.replacePuzzle(date);
      this.message.set(`Replaced the grid for ${date}.`);
    });
  }

  private async load(): Promise<void> {
    this.problem.set(null);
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
    }
  }

  private async run(action: () => Promise<void>): Promise<void> {
    this.busy.set(true);
    this.message.set(null);
    this.problem.set(null);
    try {
      await action();
      this.confirming.set(null);
      await this.load();
    } catch (e) {
      this.problem.set(errorMessage(e));
    } finally {
      this.busy.set(false);
    }
  }
}
