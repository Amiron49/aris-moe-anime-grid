import {
  ChangeDetectionStrategy,
  Component,
  ElementRef,
  afterNextRender,
  inject,
  input,
  output,
  signal,
  viewChild,
} from '@angular/core';
import { AnimeSearchResultDto, RestrictionDto } from '../api/models';
import { ApiService, errorMessage } from '../core/api.service';
import { Skeleton } from '../shared/skeleton';

export const searchDebounceMs = 250;
export const minQueryLength = 2;

/**
 * Search dialog for one cell. Arrows move, Enter picks, Esc closes.
 */
@Component({
  selector: 'app-picker',
  changeDetection: ChangeDetectionStrategy.OnPush,
  host: { '(document:keydown.escape)': 'close.emit()' },
  imports: [Skeleton],
  template: `
    <div class="backdrop" (click)="close.emit()"></div>
    <div class="dialog" role="dialog" aria-modal="true" aria-labelledby="picker-title">
      <div class="head">
        <h2 id="picker-title">
          {{ column().label }} <span class="x">×</span> {{ row().label }}
        </h2>
        <button type="button" class="close" (click)="close.emit()" aria-label="Close">✕</button>
      </div>
      @if (current(); as current) {
        <p class="current">
          <span>Your pick: <strong>{{ current }}</strong>. Pick another anime to replace it.</span>
          <button type="button" class="remove" (click)="remove.emit()">Remove pick</button>
        </p>
      }
      @if (possible() != null) {
        <p class="possible">
          {{ possible() }} possible {{ possible() === 1 ? 'anime fits' : 'anime fit' }} this cell
        </p>
      }
      <input
        #search
        type="search"
        placeholder="Search anime…"
        autocomplete="off"
        role="combobox"
        aria-autocomplete="list"
        aria-controls="picker-results"
        [attr.aria-activedescendant]="active() >= 0 ? 'result-' + active() : null"
        [value]="query()"
        (input)="onInput($any($event.target).value)"
        (keydown)="onKey($event)" />
      @if (error()) {
        <p class="error" role="alert">{{ error() }}</p>
      }
      <ul id="picker-results" role="listbox" [attr.aria-busy]="searching() ? 'true' : null">
        @for (result of results(); track result.id; let i = $index) {
          <li
            [id]="'result-' + i"
            role="option"
            [attr.aria-selected]="i === active()"
            [class.active]="i === active()"
            (mouseenter)="active.set(i)"
            (click)="choose(result)">
            @if (result.coverUrl) {
              <img [src]="result.coverUrl" alt="" loading="lazy" referrerpolicy="no-referrer" />
            } @else {
              <span class="noimg"></span>
            }
            <span class="name">{{ result.title }}</span>
            @if (result.year) {
              <span class="year">{{ result.year }}</span>
            }
          </li>
        } @empty {
          @if (searching()) {
            @for (width of dummyWidths; track $index) {
              <li class="dummy" aria-hidden="true" inert>
                <app-skeleton shape="image" />
                <span class="name"><app-skeleton [width]="width" /></span>
                <app-skeleton width="2.2em" />
              </li>
            }
          } @else if (searchError()) {
            <li class="none" role="alert">{{ searchError() }}</li>
          } @else if (searched() && query().trim().length >= minLength) {
            <li class="none">No anime found.</li>
          }
        }
      </ul>
    </div>
  `,
  styles: `
    .backdrop { position: fixed; inset: 0; background: rgba(0, 0, 0, 0.4); z-index: 10; }
    .dialog {
      position: fixed; z-index: 11; left: 50%; transform: translateX(-50%);
      /* dvh follows the phone browser's toolbars (vh runs behind them); safe-area insets keep clear of notches. */
      top: max(8vh, env(safe-area-inset-top)); top: max(8dvh, env(safe-area-inset-top));
      width: min(32rem, calc(100vw - 1rem)); display: flex; flex-direction: column;
      max-height: calc(92vh - env(safe-area-inset-top) - env(safe-area-inset-bottom));
      max-height: min(84dvh, calc(100dvh - max(8dvh, env(safe-area-inset-top)) - max(0.5rem, env(safe-area-inset-bottom))));
      background: var(--bg); border: 1px solid var(--fg); padding: 0.75rem; box-sizing: border-box;
    }
    .head { display: flex; align-items: flex-start; gap: 0.5rem; }
    h2 { font-size: 1rem; margin: 0 0 0.5rem; flex: 1; }
    .x { font-weight: normal; }
    .current { display: flex; flex-wrap: wrap; align-items: center; gap: 0.5rem; margin: -0.25rem 0 0.5rem; font-size: 0.9rem; }
    .remove { min-height: 2.25rem; border: 1px solid var(--fg); background: var(--bg); color: var(--fg); cursor: pointer; }
    .possible { margin: -0.25rem 0 0.5rem; font-size: 0.85rem; color: var(--muted); }
    .close { min-width: 2.75rem; min-height: 2.75rem; border: 1px solid var(--fg); background: var(--bg); cursor: pointer; }
    input { font: inherit; font-size: 1rem; padding: 0.6rem; border: 1px solid var(--fg); width: 100%; box-sizing: border-box; }
    .error { margin: 0.5rem 0 0; font-weight: bold; }
    ul { list-style: none; margin: 0.5rem 0 0; padding: 0; overflow-y: auto; min-height: 0; overscroll-behavior: contain; }
    li { display: flex; align-items: center; gap: 0.5rem; min-height: 2.75rem; padding: 0.125rem 0.25rem; cursor: pointer; border-bottom: 1px solid var(--line); }
    li.active { background: var(--fg); color: var(--bg); }
    li.none { cursor: default; color: var(--muted); }
    li.dummy { cursor: default; pointer-events: none; }
    img, .noimg { width: 2rem; height: 2.75rem; object-fit: cover; flex: none; background: var(--surface); }
    .name { flex: 1; }
    .year { color: inherit; opacity: 0.7; font-size: 0.85rem; }
  `,
})
export class PickerComponent {
  private readonly api = inject(ApiService);

  readonly column = input.required<RestrictionDto>();
  readonly row = input.required<RestrictionDto>();
  /** How many anime fit this cell. Doesn't change while typing. */
  readonly possible = input<number | null>(null);
  readonly date = input<string | undefined>(undefined);
  /** The ID from an unlisted grid's link, when the picker is for that grid. */
  readonly unlisted = input<string | undefined>(undefined);
  /** Set by the parent after a wrong guess. */
  readonly error = input<string | null>(null);
  /** The title of the cell's current pick, when picks can be changed (practice grids). */
  readonly current = input<string | null>(null);
  readonly picked = output<AnimeSearchResultDto>();
  /** Asks to remove the current pick. */
  readonly remove = output<void>();
  readonly close = output<void>();

  protected readonly minLength = minQueryLength;
  protected readonly query = signal('');
  protected readonly results = signal<AnimeSearchResultDto[]>([]);
  protected readonly active = signal(-1);
  protected readonly searched = signal(false);
  /** Why the last search failed (rate limited, offline), instead of pretending nothing matched. */
  protected readonly searchError = signal<string | null>(null);
  /** From the keystroke until the results are in: stand-in rows show, and Enter waits for real ones. */
  protected readonly searching = signal(false);
  protected readonly dummyWidths = ['70%', '45%', '60%', '80%', '50%'];

  private readonly searchBox = viewChild.required<ElementRef<HTMLInputElement>>('search');
  private timer: ReturnType<typeof setTimeout> | undefined;
  private requestNumber = 0;

  constructor() {
    afterNextRender(() => this.searchBox().nativeElement.focus());
  }

  /** Called by the parent after a wrong guess: keep the dialog open, clear the selection. */
  clearSelection(): void {
    this.active.set(-1);
    this.searchBox().nativeElement.focus();
  }

  protected onInput(value: string): void {
    this.query.set(value);
    clearTimeout(this.timer);
    if (value.trim().length < minQueryLength) {
      this.results.set([]);
      this.active.set(-1);
      this.searched.set(false);
      this.searching.set(false);
      return;
    }
    // The old results don't match what's typed any more; don't let Enter or a click pick one of them.
    this.results.set([]);
    this.active.set(-1);
    this.searching.set(true);
    this.timer = setTimeout(() => this.runSearch(value.trim()), searchDebounceMs);
  }

  protected onKey(event: KeyboardEvent): void {
    const count = this.results().length;
    if (event.key === 'ArrowDown' && count) {
      event.preventDefault();
      this.active.update((i) => (i + 1) % count);
    } else if (event.key === 'ArrowUp' && count) {
      event.preventDefault();
      this.active.update((i) => (i <= 0 ? count - 1 : i - 1));
    } else if (event.key === 'Enter') {
      event.preventDefault();
      if (this.searching()) return;
      const index = this.active() >= 0 ? this.active() : count === 1 ? 0 : -1;
      if (index >= 0) this.choose(this.results()[index]);
    }
  }

  protected choose(result: AnimeSearchResultDto): void {
    this.picked.emit(result);
  }

  private async runSearch(query: string): Promise<void> {
    const request = ++this.requestNumber;
    try {
      const results = await this.api.search(query, { date: this.date(), unlisted: this.unlisted() });
      if (request !== this.requestNumber) return;
      this.searchError.set(null);
      this.results.set(results);
      this.active.set(results.length ? 0 : -1);
    } catch (e) {
      if (request !== this.requestNumber) return;
      this.searchError.set(errorMessage(e));
      this.results.set([]);
      this.active.set(-1);
    }
    this.searching.set(false);
    this.searched.set(true);
  }
}
