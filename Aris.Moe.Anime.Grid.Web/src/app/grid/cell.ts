import { ChangeDetectionStrategy, Component, computed, input, output } from '@angular/core';
import { CellDto } from '../api/models';
import { animeOf, emojiFor, tierLabel } from '../core/tiers';

/**
 * One cell of the grid: empty (tappable), filled, or a placeholder for an anime that no longer exists.
 */
@Component({
  selector: 'app-cell',
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @if (cell().isPlaceholder) {
      <div class="filled placeholder" data-state="placeholder">
        <span class="title">Anime no longer available</span>
      </div>
    } @else if (anime(); as anime) {
      @if (editable()) {
        <button
          type="button"
          class="filled editable"
          data-state="filled"
          [attr.aria-label]="'Change or remove ' + anime.title"
          (click)="pick.emit(cell().index ?? 0)">
          @if (anime.coverUrl) {
            <img [src]="anime.coverUrl" alt="" loading="lazy" referrerpolicy="no-referrer" />
          }
          <span class="title">{{ anime.title }}</span>
          <span class="tier">{{ emoji() }} {{ tier() }} · {{ cell().score }}</span>
        </button>
      } @else {
        <div class="filled" data-state="filled">
          @if (anime.coverUrl) {
            <img [src]="anime.coverUrl" alt="" loading="lazy" referrerpolicy="no-referrer" />
          }
          <span class="title">{{ anime.title }}</span>
          <span class="tier">{{ emoji() }} {{ tier() }} · {{ cell().score }}</span>
        </div>
      }
    } @else {
      <button
        type="button"
        class="empty"
        data-state="empty"
        [class.flash]="flash()"
        [disabled]="locked()"
        [attr.aria-label]="label()"
        (click)="pick.emit(cell().index ?? 0)">
        @if (!locked()) {
          <span aria-hidden="true">+</span>
        }
      </button>
    }
  `,
  styles: `
    :host { display: block; aspect-ratio: 1; min-width: 2.75rem; min-height: 2.75rem; }
    .empty, .filled { width: 100%; height: 100%; box-sizing: border-box; }
    .empty {
      border: 0; background: var(--bg); font-size: 1.5rem; cursor: pointer; color: var(--fg);
    }
    .empty:hover:not(:disabled), .empty:focus-visible { background: var(--surface); }
    .empty:disabled { cursor: default; background: var(--surface); }
    .empty.flash { outline: 3px solid var(--fg); outline-offset: -3px; animation: shake 0.3s; }
    .filled { position: relative; display: flex; flex-direction: column; justify-content: flex-end; overflow: hidden; }
    .filled img { position: absolute; inset: 0; width: 100%; height: 100%; object-fit: cover; }
    .title, .tier {
      position: relative; background: color-mix(in srgb, var(--bg) 92%, transparent); color: var(--fg); padding: 0.0625rem 0.1875rem;
      font-size: 0.7rem; line-height: 1.15; overflow: hidden;
    }
    .title { display: -webkit-box; -webkit-line-clamp: 2; -webkit-box-orient: vertical; }
    .filled.editable { border: 0; padding: 0; margin: 0; font: inherit; text-align: left; cursor: pointer; background: var(--surface); }
    .filled.editable:focus-visible { outline: 3px solid var(--fg); outline-offset: -3px; }
    .placeholder { justify-content: center; text-align: center; background: var(--surface); }
    @keyframes shake { 25% { transform: translateX(-3px); } 75% { transform: translateX(3px); } }
  `,
})
export class CellComponent {
  readonly cell = input.required<CellDto>();
  readonly flash = input(false);
  /** True when the round is over: empty cells stay empty. */
  readonly locked = input(false);
  readonly label = input('Pick an anime for this cell');
  /** True when a filled cell's pick can be changed or removed (practice grids): tapping it opens the picker. */
  readonly editable = input(false);
  readonly pick = output<number>();

  protected readonly anime = computed(() => animeOf(this.cell()));
  protected readonly emoji = computed(() => emojiFor(this.cell().tier));
  protected readonly tier = computed(() => tierLabel[this.cell().tier ?? ''] ?? '');
}
