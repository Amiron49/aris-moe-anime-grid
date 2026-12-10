import { ChangeDetectionStrategy, Component, OnInit, PendingTasks, inject, signal } from '@angular/core';
import { DatePipe } from '@angular/common';
import { RouterLink } from '@angular/router';
import { AdminCustomGridDto, GridGenerationMode } from '../api/models';
import { ApiService, errorMessage } from '../core/api.service';
import { copyText, customGridLink } from '../core/share';
import { Skeleton, SkeletonRegion } from '../shared/skeleton';

/** Longest name the server takes. */
export const maxNameLength = 80;

/**
 * Custom grids: generated on demand, not tied to a day, played through a direct link. Plays of them never count
 * toward stats, streaks or leaderboards.
 */
@Component({
  selector: 'app-admin-custom-grids',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [DatePipe, RouterLink, Skeleton, SkeletonRegion],
  template: `
    <section class="create">
      <h3>New custom grid</h3>
      <p class="note">
        A custom grid isn't tied to a day. Share its link and anyone can play it. Plays never count toward stats,
        streaks or leaderboards, and the grid doesn't show up in the archive.
      </p>
      <div class="bar">
        <label>
          Name
          <input #nameInput type="text" [maxLength]="maxNameLength" placeholder="optional" [value]="name()"
            (input)="name.set(nameInput.value)" [disabled]="busy()" />
        </label>
        <label>
          Mode
          <select #modeInput [value]="mode()" (change)="mode.set($any(modeInput.value))" [disabled]="busy()">
            <option value="Normal">Normal</option>
            <option value="Hardest">Hardest still valid</option>
          </select>
        </label>
        <label>
          Min answers per cell
          <input #minInput type="number" min="1" step="1" placeholder="configured" class="number"
            [value]="minMatches() ?? ''" (input)="setMinMatches(minInput.value)" [disabled]="busy()" />
        </label>
        <button type="button" (click)="create()" [disabled]="busy()">
          {{ mode() === 'Hardest' ? 'Generate hardest' : 'Generate' }}
        </button>
      </div>
      <p class="note">
        Players see the name above the grid.
        @if (mode() === 'Hardest') { Hardest takes a few seconds. }
      </p>
    </section>

    @if (message()) {
      <p class="message" role="status">{{ message() }}</p>
    }
    @if (problem()) {
      <p class="problem" role="alert">{{ problem() }}</p>
    }

    @if (grids(); as list) {
      @for (g of list; track g.gridId) {
        <article>
          <header>
            <h3>
              {{ g.name || 'Untitled grid' }}
              <span class="note">made {{ g.createdAt | date: 'medium' }}</span>
            </h3>
            <span class="note">
              {{ g.stats?.players }} played · {{ g.stats?.finished }} finished · {{ g.stats?.gaveUp }} gave up
              @if (g.stats?.averageScore != null) { · avg score {{ g.stats?.averageScore }} }
              @if (g.difficulty != null) { · difficulty {{ g.difficulty }}/100 }
            </span>
          </header>

          <div class="bar link">
            <a [routerLink]="['/g', g.link]"><code>{{ url(g) }}</code></a>
            <button type="button" (click)="copy(g)">Copy link</button>
            @if (copied() === g.gridId) { <span class="note" role="status">Copied</span> }
          </div>

          <table class="grid">
            <thead>
              <tr>
                <th></th>
                @for (c of g.columns; track $index) {
                  <th scope="col" [title]="c.description ?? ''">{{ c.label }}</th>
                }
              </tr>
            </thead>
            <tbody>
              @for (r of g.rows; track $index; let row = $index) {
                <tr>
                  <th scope="row" [title]="r.description ?? ''">{{ r.label }}</th>
                  @for (c of g.columns; track $index; let column = $index) {
                    <td [class.thin]="matches(g, row, column) < 10" [title]="'Difficulty ' + difficulty(g, row, column) + '/100'">
                      {{ matches(g, row, column) }}
                    </td>
                  }
                </tr>
              }
            </tbody>
          </table>

          @if (confirming() === g.gridId) {
            <p>
              Take this grid down? The link stops working.
              @if ((g.stats?.players ?? 0) > 0) { Existing plays are kept, still outside stats. }
            </p>
            <button type="button" class="danger" (click)="remove(g)" [disabled]="busy()">Yes, take it down</button>
            <button type="button" (click)="confirming.set(null)">Cancel</button>
          } @else {
            <button type="button" (click)="confirming.set(g.gridId ?? null)" [disabled]="busy()">Take down…</button>
          }
        </article>
      } @empty {
        <p class="note">No custom grids yet.</p>
      }
    } @else if (!problem()) {
      <app-skeleton-region label="Loading custom grids…">
        <article>
          <header><h3><app-skeleton width="10em" /></h3></header>
          <app-skeleton shape="block" height="8rem" />
        </article>
      </app-skeleton-region>
    }
  `,
  styles: `
    .bar { display: flex; gap: 0.5rem; align-items: center; flex-wrap: wrap; margin-bottom: 0.5rem; }
    .bar label { display: flex; gap: 0.5rem; align-items: center; }
    input, select { font: inherit; padding: 0.2rem 0.4rem; }
    input.number { width: 7em; }
    button { font: inherit; padding: 0.3rem 0.75rem; border: 1px solid var(--fg); background: var(--bg); cursor: pointer;
      margin-right: 0.35rem; }
    button:disabled { opacity: 0.5; cursor: default; }
    button.danger { background: var(--fg); color: var(--bg); }
    .create, article { border: 1px solid var(--fg); padding: 0.75rem; margin-bottom: 1rem; }
    header { display: flex; justify-content: space-between; flex-wrap: wrap; gap: 0.25rem 1rem; align-items: baseline; }
    h3 { font-size: 1rem; margin: 0 0 0.5rem; }
    h3 .note { font-weight: normal; margin-left: 0.35rem; }
    .link code { word-break: break-all; }
    .grid { border-collapse: collapse; margin: 0.25rem 0 0.75rem; font-size: 0.85rem; }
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
export class AdminCustomGrids implements OnInit {
  private readonly api = inject(ApiService);
  private readonly pendingTasks = inject(PendingTasks);

  readonly maxNameLength = maxNameLength;
  /** Null until the first load is done. */
  readonly grids = signal<AdminCustomGridDto[] | null>(null);
  readonly busy = signal(false);
  readonly name = signal('');
  readonly mode = signal<GridGenerationMode>('Normal');
  readonly minMatches = signal<number | null>(null);
  readonly confirming = signal<string | null>(null);
  readonly copied = signal<string | null>(null);
  readonly message = signal<string | null>(null);
  readonly problem = signal<string | null>(null);

  async ngOnInit(): Promise<void> {
    // A pending task, so the app counts as busy (and tests wait) until the first load is done.
    const done = this.pendingTasks.add();
    try {
      await this.load();
    } finally {
      done();
    }
  }

  url(g: AdminCustomGridDto): string {
    return customGridLink(g.link ?? '');
  }

  matches(g: AdminCustomGridDto, row: number, column: number): number {
    const size = g.columns?.length ?? 0;
    return g.cells?.find((c) => c.index === row * size + column)?.possibleMatches ?? 0;
  }

  difficulty(g: AdminCustomGridDto, row: number, column: number): number {
    const size = g.columns?.length ?? 0;
    return g.cells?.find((c) => c.index === row * size + column)?.difficulty ?? 0;
  }

  setMinMatches(value: string): void {
    const n = Number.parseInt(value, 10);
    this.minMatches.set(Number.isFinite(n) && n > 0 ? n : null);
  }

  create(): Promise<void> {
    return this.run(async () => {
      const grid = await this.api.createCustomGrid({
        mode: this.mode(),
        minMatches: this.minMatches() ?? undefined,
        name: this.name(),
      });
      this.name.set('');
      const difficulty = grid.difficulty != null ? ` (difficulty ${grid.difficulty}/100)` : '';
      this.message.set(`Made a new ${this.mode() === 'Hardest' ? 'hardest ' : ''}grid${difficulty}: ${this.url(grid)}`);
    });
  }

  remove(g: AdminCustomGridDto): Promise<void> {
    return this.run(async () => {
      await this.api.deleteCustomGrid(g.gridId ?? '');
      this.message.set(`Took down ${g.name || 'the grid'}; its link no longer works.`);
    });
  }

  async copy(g: AdminCustomGridDto): Promise<void> {
    if (await copyText(this.url(g))) this.copied.set(g.gridId ?? null);
  }

  private async load(): Promise<void> {
    try {
      this.grids.set(await this.api.customGrids());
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
