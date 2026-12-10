import { ChangeDetectionStrategy, Component, OnInit, inject, input, output, signal } from '@angular/core';
import { AdminCellPreviewDto, AdminGridDraftDto, AdminRestrictionDto, GridGenerationMode } from '../api/models';
import { ApiService, PuzzleGeneration, errorMessage } from '../core/api.service';
import { Skeleton } from '../shared/skeleton';

/** The parts of a draft or stored grid that the clue table shows. */
export interface GridPreview {
  columns?: AdminRestrictionDto[] | null;
  rows?: AdminRestrictionDto[] | null;
  cells?: AdminCellPreviewDto[] | null;
}

/** How many anime fit a cell of a previewed grid. */
export function matchesAt(g: GridPreview, row: number, column: number): number {
  const size = g.columns?.length ?? 0;
  return g.cells?.find((c) => c.index === row * size + column)?.possibleMatches ?? 0;
}

/** A grid's clues with how many anime fit each cell (hover for its difficulty). */
@Component({
  selector: 'app-grid-clues',
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <table class="grid">
      <thead>
        <tr>
          <th></th>
          @for (c of grid().columns; track $index) {
            <th scope="col" [title]="c.description ?? ''">{{ c.label }}</th>
          }
        </tr>
      </thead>
      <tbody>
        @for (r of grid().rows; track $index; let row = $index) {
          <tr>
            <th scope="row" [title]="r.description ?? ''">{{ r.label }}</th>
            @for (c of grid().columns; track $index; let column = $index) {
              <td [class.thin]="matches(row, column) < 10" [title]="'Difficulty ' + difficulty(row, column) + '/100'">
                {{ matches(row, column) }}
              </td>
            }
          </tr>
        }
      </tbody>
    </table>
  `,
  styles: `
    .grid { border-collapse: collapse; margin: 0.25rem 0 0.5rem; font-size: 0.85rem; }
    .grid th, .grid td { border: 1px solid var(--line); padding: 0.3rem 0.45rem; }
    .grid thead th { vertical-align: bottom; max-width: 9rem; }
    .grid tbody th { text-align: left; max-width: 11rem; font-weight: normal; }
    .grid td { text-align: center; min-width: 3rem; font-variant-numeric: tabular-nums; }
    .grid td.thin { background: var(--danger-bg); }
  `,
})
export class GridClues {
  readonly grid = input.required<GridPreview>();

  matches(row: number, column: number): number {
    return matchesAt(this.grid(), row, column);
  }

  difficulty(row: number, column: number): number {
    const g = this.grid();
    const size = g.columns?.length ?? 0;
    return g.cells?.find((c) => c.index === row * size + column)?.difficulty ?? 0;
  }
}

/**
 * Generates a grid to look at before anything is stored: pick a mode and minimum, look at the preview, generate
 * another until it's right, then confirm. What confirming does is up to the page using it (use it for a day, replace a
 * day's grid, save a special grid); put anything that goes with it (a name field, a warning) inside the tag.
 * Generates the first preview as soon as it opens.
 */
@Component({
  selector: 'app-grid-draft-editor',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [GridClues, Skeleton],
  template: `
    <div class="editor">
      <div class="bar">
        <label>
          Mode
          <select #modeInput [value]="mode()" (change)="mode.set($any(modeInput.value))" [disabled]="busy()">
            <option value="Normal">Normal</option>
            <option value="Hardest">Hardest still valid</option>
          </select>
        </label>
        <label>
          Min answers per cell
          <input #minInput class="min" type="number" min="1" step="1" placeholder="configured"
            [value]="minMatches() ?? ''" (input)="setMinMatches(minInput.value)" [disabled]="busy()" />
        </label>
        <button type="button" (click)="generate()" [disabled]="busy() || working()">
          {{ draft() ? 'Generate another' : 'Generate preview' }}
        </button>
      </div>
      @if (mode() === 'Hardest') {
        <p class="note">
          Hardest picks the clues whose best-known answers are the most obscure, while every cell keeps at least the
          minimum number of answers. This takes a few seconds.
        </p>
      }
      @if (problem()) {
        <p class="problem" role="alert">{{ problem() }}</p>
      }

      @if (draft(); as d) {
        <p class="note status" role="status">
          Preview, not saved yet{{ d.difficulty != null ? ' · difficulty ' + d.difficulty + '/100' : '' }}.
        </p>
        <app-grid-clues [grid]="d" [class.stale]="busy()" />
      } @else if (busy()) {
        <p class="note"><app-skeleton width="14em" /></p>
      }

      <ng-content />

      <div class="bar">
        @if (draft(); as d) {
          <button type="button" class="confirm" [class.danger]="danger()" (click)="confirm()"
            [disabled]="busy() || working()">
            {{ confirmLabel() }}
          </button>
        }
        <button type="button" (click)="cancelled.emit()" [disabled]="working()">Cancel</button>
      </div>
    </div>
  `,
  styles: `
    .editor { border-top: 1px dashed var(--fg); margin-top: 0.75rem; padding-top: 0.5rem; }
    .bar { display: flex; gap: 0.5rem; align-items: center; flex-wrap: wrap; margin: 0.5rem 0; }
    label { display: flex; gap: 0.5rem; align-items: center; }
    input, select { font: inherit; padding: 0.2rem 0.4rem; }
    .min { width: 7em; }
    button { font: inherit; padding: 0.3rem 0.75rem; border: 1px solid var(--fg); background: var(--bg); cursor: pointer;
      margin-right: 0.35rem; }
    button:disabled { opacity: 0.5; cursor: default; }
    button.confirm { background: var(--fg); color: var(--bg); }
    button.confirm.danger { border-color: var(--danger); background: var(--danger); }
    .stale { opacity: 0.5; }
    .note { font-size: 0.85rem; color: var(--muted); margin: 0.25rem 0; }
    .problem { border: 2px solid var(--danger); padding: 0.5rem; }
  `,
})
export class GridDraftEditor implements OnInit {
  private readonly api = inject(ApiService);

  /** The day the grid is for, so it avoids the clues of the days around it. None for a special grid. */
  readonly date = input<string | undefined>(undefined);
  /** The confirm button's text, like "Use for this day" or "Save and get link". */
  readonly confirmLabel = input.required<string>();
  /** Whether confirming throws something away (a played grid), so the button looks dangerous. */
  readonly danger = input(false);
  /** Set by the page while it acts on a confirmed draft. */
  readonly working = input(false);

  /** The admin wants this draft. */
  readonly confirmed = output<AdminGridDraftDto>();
  readonly cancelled = output<void>();

  readonly mode = signal<GridGenerationMode>('Normal');
  readonly minMatches = signal<number | null>(null);
  readonly draft = signal<AdminGridDraftDto | null>(null);
  readonly busy = signal(false);
  readonly problem = signal<string | null>(null);

  ngOnInit(): void {
    void this.generate();
  }

  setMinMatches(value: string): void {
    const n = Number.parseInt(value, 10);
    this.minMatches.set(Number.isFinite(n) && n > 0 ? n : null);
  }

  /** Generates a new preview; the old one is dropped. */
  async generate(): Promise<void> {
    if (this.busy()) return;
    this.busy.set(true);
    this.problem.set(null);
    try {
      const generation: PuzzleGeneration = { mode: this.mode(), minMatches: this.minMatches() ?? undefined };
      this.draft.set(await this.api.draftGrid(this.date(), generation));
    } catch (e) {
      this.problem.set(errorMessage(e));
    } finally {
      this.busy.set(false);
    }
  }

  confirm(): void {
    const draft = this.draft();
    if (draft && !this.busy() && !this.working()) this.confirmed.emit(draft);
  }
}
