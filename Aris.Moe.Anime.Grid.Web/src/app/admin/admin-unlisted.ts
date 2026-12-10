import { ChangeDetectionStrategy, Component, OnInit, PendingTasks, inject, signal } from '@angular/core';
import { DatePipe, NgTemplateOutlet } from '@angular/common';
import { RouterLink } from '@angular/router';
import { AdminCellPreviewDto, AdminRestrictionDto, AdminUnlistedDraftDto, AdminUnlistedGridDto, GridGenerationMode } from '../api/models';
import { ApiService, PuzzleGeneration, errorMessage } from '../core/api.service';
import { copyText, unlistedLink } from '../core/share';
import { Skeleton, SkeletonRegion } from '../shared/skeleton';

/** Longest name the server takes. */
export const maxNameLength = 100;

/** The parts of a draft or saved grid that the clue table shows. */
interface GridPreview {
  columns?: AdminRestrictionDto[] | null;
  rows?: AdminRestrictionDto[] | null;
  cells?: AdminCellPreviewDto[] | null;
}

/**
 * Special grids: made outside the daily schedule and played by anyone with the link. Their plays never count for
 * stats, streaks or leaderboards. A new one is a draft to look at first; only saving it stores it and gives it a link.
 */
@Component({
  selector: 'app-admin-unlisted',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [DatePipe, NgTemplateOutlet, RouterLink, Skeleton, SkeletonRegion],
  template: `
    <ng-template #clues let-g>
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
                <td [class.thin]="matches(g, row, column) < 10">{{ matches(g, row, column) }}</td>
              }
            </tr>
          }
        </tbody>
      </table>
    </ng-template>

    <section class="generation">
      <h3>New special grid</h3>
      <p class="note">
        A special grid isn't tied to a day. Anyone with its link can play it, and their plays don't count for stats,
        streaks or the leaderboard.
      </p>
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
        <button type="button" (click)="generate()" [disabled]="busy()">
          {{ draft() ? 'Generate another' : mode() === 'Hardest' ? 'Generate hardest preview' : 'Generate preview' }}
        </button>
      </div>

      @if (draft(); as d) {
        <div class="draft" aria-label="Preview">
          <p class="note">
            Preview, not saved yet{{ d.difficulty != null ? ' · difficulty ' + d.difficulty + '/100' : '' }}.
            Nobody can play it until you save it.
          </p>
          <ng-container *ngTemplateOutlet="clues; context: { $implicit: d }" />
          <div class="bar">
            <label>
              Name
              <input #nameInput class="name-input" type="text" [maxLength]="maxNameLength"
                placeholder="optional, players see it" [value]="name()" (input)="name.set(nameInput.value)"
                (keydown.enter)="save()" [disabled]="busy()" />
            </label>
            <button type="button" class="primary" (click)="save()" [disabled]="busy()">Save and get link</button>
            <button type="button" (click)="discard()" [disabled]="busy()">Discard</button>
          </div>
        </div>
      }
    </section>

    @if (message()) {
      <p class="message" role="status">{{ message() }}</p>
    }
    @if (problem()) {
      <p class="problem" role="alert">{{ problem() }}</p>
    }

    @if (grids(); as grids) {
      @for (g of grids; track g.gridId) {
        <article>
          <header>
            @if (renaming() === g.gridId) {
              <div class="bar">
                <input #renameInput class="name-input" type="text" [maxLength]="maxNameLength" [value]="g.name ?? ''"
                  aria-label="New name" placeholder="no name" (keydown.enter)="rename(g, renameInput.value)" />
                <button type="button" (click)="rename(g, renameInput.value)" [disabled]="busy()">Save name</button>
                <button type="button" (click)="renaming.set(null)">Cancel</button>
              </div>
            } @else {
              <h3>
                {{ g.name || 'Special grid' }}
                <button type="button" class="small" (click)="renaming.set(g.gridId ?? null)" [disabled]="busy()">Rename</button>
                <span class="created note">made {{ g.createdAt | date: 'medium' }}</span>
              </h3>
            }
            <span class="note">
              {{ g.stats?.players }} played · {{ g.stats?.finished }} finished · {{ g.stats?.gaveUp }} gave up
              @if (g.stats?.averageScore != null) { · avg score {{ g.stats?.averageScore }} }
              @if (g.difficulty != null) { · difficulty {{ g.difficulty }}/100 }
            </span>
          </header>
          <div class="bar link">
            <input class="url" type="text" readonly [value]="link(g)" (focus)="$any($event.target).select()"
              [attr.aria-label]="'Link to ' + (g.name || 'this special grid')" />
            <button type="button" (click)="copy(g)">Copy link</button>
            <a [routerLink]="['/g', g.linkId]">Open</a>
          </div>
          <ng-container *ngTemplateOutlet="clues; context: { $implicit: g }" />
          @if (confirming() === g.gridId) {
            <p>
              Turn off this link? Nobody can open the grid afterwards.
              @if (g.stats?.players) { Its {{ g.stats?.players }} plays stay in the database. }
            </p>
            <button type="button" class="danger" (click)="remove(g)" [disabled]="busy()">Turn off link</button>
            <button type="button" (click)="confirming.set(null)">Cancel</button>
          } @else {
            <button type="button" (click)="confirming.set(g.gridId ?? null)" [disabled]="busy()">Turn off…</button>
          }
        </article>
      } @empty {
        <p class="note">No special grids yet.</p>
      }
    } @else if (!problem()) {
      <app-skeleton-region label="Loading special grids…">
        <article>
          <header><h3><app-skeleton width="10em" /></h3></header>
          <app-skeleton width="24em" />
        </article>
      </app-skeleton-region>
    }
  `,
  styles: `
    .bar { display: flex; gap: 0.5rem; align-items: center; flex-wrap: wrap; margin-bottom: 0.5rem; }
    button { font: inherit; padding: 0.3rem 0.75rem; border: 1px solid var(--fg); background: var(--bg); cursor: pointer;
      margin-right: 0.35rem; }
    button:disabled { opacity: 0.5; cursor: default; }
    button.danger, button.primary { background: var(--fg); color: var(--bg); }
    .draft { border-top: 1px dashed var(--fg); margin-top: 0.75rem; padding-top: 0.5rem; }
    .generation { border: 1px solid var(--fg); padding: 0.75rem; margin-bottom: 1rem; }
    .generation label { display: flex; gap: 0.5rem; align-items: center; }
    input, select { font: inherit; padding: 0.2rem 0.4rem; }
    .min { width: 7em; }
    .name-input { width: 16em; max-width: 100%; }
    button.small { font-size: 0.8rem; padding: 0.1rem 0.4rem; margin-left: 0.35rem; font-weight: normal; }
    .url { flex: 1 1 18rem; min-width: 0; }
    article { border: 1px solid var(--fg); padding: 0.75rem; margin-bottom: 0.75rem; }
    header { display: flex; justify-content: space-between; flex-wrap: wrap; gap: 0.25rem 1rem; align-items: baseline; }
    h3 { font-size: 1rem; margin: 0 0 0.5rem; }
    .created { font-weight: normal; margin-left: 0.35rem; }
    .grid { border-collapse: collapse; margin: 0.25rem 0 0.5rem; font-size: 0.85rem; }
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
export class AdminUnlisted implements OnInit {
  private readonly api = inject(ApiService);
  private readonly pendingTasks = inject(PendingTasks);

  readonly maxNameLength = maxNameLength;
  /** Null until the list has loaded. */
  readonly grids = signal<AdminUnlistedGridDto[] | null>(null);
  readonly busy = signal(false);
  readonly confirming = signal<string | null>(null);
  /** The grid whose name is being edited. */
  readonly renaming = signal<string | null>(null);
  readonly message = signal<string | null>(null);
  readonly problem = signal<string | null>(null);
  readonly mode = signal<GridGenerationMode>('Normal');
  readonly minMatches = signal<number | null>(null);
  readonly name = signal('');
  /** The generated grid being looked at, not saved yet. */
  readonly draft = signal<AdminUnlistedDraftDto | null>(null);

  async ngOnInit(): Promise<void> {
    // A pending task, so the app counts as busy (and tests wait) until the first load is done.
    const done = this.pendingTasks.add();
    try {
      await this.load();
    } finally {
      done();
    }
  }

  link(g: AdminUnlistedGridDto): string {
    return unlistedLink(g.linkId ?? '');
  }

  matches(g: GridPreview, row: number, column: number): number {
    const size = g.columns?.length ?? 0;
    return g.cells?.find((c) => c.index === row * size + column)?.possibleMatches ?? 0;
  }

  setMinMatches(value: string): void {
    const n = Number.parseInt(value, 10);
    this.minMatches.set(Number.isFinite(n) && n > 0 ? n : null);
  }

  /** Generates a draft to look at; replaces any draft already shown. */
  generate(): Promise<void> {
    return this.run(async () => {
      const generation: PuzzleGeneration = { mode: this.mode(), minMatches: this.minMatches() ?? undefined };
      this.draft.set(await this.api.draftUnlistedGrid(generation));
    }, false);
  }

  /** Saves the draft: from now on it is stored and has a link. */
  save(): Promise<void> {
    const draft = this.draft();
    if (!draft?.draftId || this.busy()) return Promise.resolve();
    return this.run(async () => {
      const grid = await this.api.createUnlistedGrid(draft.draftId!, this.name().trim() || null);
      this.draft.set(null);
      this.name.set('');
      const copied = await copyText(this.link(grid));
      this.message.set(
        `Saved ${grid.name ? `“${grid.name}”` : 'the special grid'}.` + (copied ? ' Its link is copied.' : ''),
      );
    });
  }

  discard(): void {
    this.draft.set(null);
    this.message.set(null);
    this.problem.set(null);
  }

  async copy(g: AdminUnlistedGridDto): Promise<void> {
    const copied = await copyText(this.link(g));
    this.message.set(copied ? 'Link copied.' : 'Could not copy the link; select it and copy it yourself.');
  }

  rename(g: AdminUnlistedGridDto, name: string): Promise<void> {
    return this.run(async () => {
      const trimmed = name.trim();
      await this.api.renameUnlistedGrid(g.gridId ?? '', trimmed || null);
      this.renaming.set(null);
      this.message.set(trimmed ? `Renamed it to “${trimmed}”.` : 'Removed the name.');
    });
  }

  remove(g: AdminUnlistedGridDto): Promise<void> {
    return this.run(async () => {
      await this.api.deleteUnlistedGrid(g.gridId ?? '');
      this.message.set(`Turned off the link of ${g.name ? `“${g.name}”` : 'the special grid'}.`);
    });
  }

  private async load(): Promise<void> {
    try {
      this.grids.set(await this.api.unlistedGrids());
    } catch (e) {
      this.problem.set(errorMessage(e));
    }
  }

  /** Runs an admin action; with reload, the list is loaded again afterwards. */
  private async run(action: () => Promise<void>, reload = true): Promise<void> {
    this.busy.set(true);
    this.message.set(null);
    this.problem.set(null);
    try {
      await action();
      this.confirming.set(null);
      if (reload) await this.load();
    } catch (e) {
      this.problem.set(errorMessage(e));
    } finally {
      this.busy.set(false);
    }
  }
}
