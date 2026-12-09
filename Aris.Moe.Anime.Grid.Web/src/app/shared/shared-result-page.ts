import { ChangeDetectionStrategy, Component, computed, inject, input, signal, effect } from '@angular/core';
import { Title } from '@angular/platform-browser';
import { RouterLink } from '@angular/router';
import { SharedCellDto, SharedResultDto } from '../api/models';
import { ApiService, errorMessage } from '../core/api.service';
import { emojiFor, tierLabel } from '../core/tiers';
import { TitleService } from '../core/titles';
import { Skeleton, SkeletonRegion } from '../shared/skeleton';

/**
 * Someone's finished grid, opened from its share link. Shows the score and the rarity of each cell, never the anime,
 * unless the viewer has finished that day's grid too.
 */
@Component({
  selector: 'app-shared-result-page',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [RouterLink, Skeleton, SkeletonRegion],
  template: `
    @if (result(); as r) {
      <h2>{{ heading() }}</h2>
      <p class="score">
        <strong>{{ r.totalScore }}</strong> / {{ r.maxScore }} points · {{ count(r.mistakeCount, 'mistake') }} ·
        {{ count(r.guessCount, 'guess', 'guesses') }}
        @if (r.gaveUp) {
          (gave up)
        }
      </p>

      <table class="grid" [attr.aria-label]="r.revealed ? 'Their grid' : 'Their grid by rarity, without the anime'">
        <thead>
          <tr>
            <td></td>
            @for (column of r.columns; track $index) {
              <th scope="col">{{ column.label }}</th>
            }
          </tr>
        </thead>
        <tbody>
          @for (row of r.rows; track $index; let rowIndex = $index) {
            <tr>
              <th scope="row">{{ row.label }}</th>
              @for (cell of rowCells(rowIndex); track cell.index) {
                <td [class]="'cell ' + (cell.tier ?? 'empty')" [attr.aria-label]="cellLabel(cell)">
                  @if (anime(cell); as anime) {
                    @if (anime.coverUrl) {
                      <img [src]="anime.coverUrl" alt="" loading="lazy" referrerpolicy="no-referrer" />
                    }
                    <span class="title" [attr.lang]="titles.lang(anime)">{{ titles.display(anime) }}</span>
                  }
                  @if (cell.score != null) {
                    <span class="points">{{ cell.score }}</span>
                  } @else {
                    <span class="dash">-</span>
                  }
                </td>
              }
            </tr>
          }
        </tbody>
      </table>
      <p class="legend">🟩 Common · 🟨 Uncommon · 🟥 Rare · 💎 Very rare · ⬜ Empty</p>

      @if (r.isMine) {
        <p class="note">This is your grid. Anyone with the link sees it like this, minus the anime.</p>
      } @else if (r.canPlay) {
        <p class="cta">
          <a class="button" routerLink="/" [queryParams]="r.isToday ? {} : { date: r.date?.toString() }">
            {{ r.isToday ? "Play today's grid" : 'Play this grid' }}
          </a>
          <span class="note">The anime stay hidden until you've finished it yourself.</span>
        </p>
      } @else {
        <p class="cta"><a class="button" routerLink="/">Play today's grid</a></p>
      }
    } @else if (problem()) {
      <h2>Shared result</h2>
      <p role="alert">{{ problem() }}</p>
      <p><a class="button" routerLink="/">Play today's grid</a></p>
    } @else {
      <app-skeleton-region label="Loading the result…">
        <h2><app-skeleton width="18em" /></h2>
        <p class="score"><app-skeleton width="16em" /></p>
        <table class="grid">
          <thead>
            <tr>
              <td></td>
              @for (column of dummy; track $index) {
                <th scope="col"><app-skeleton [width]="column" /></th>
              }
            </tr>
          </thead>
          <tbody>
            @for (row of dummy; track $index) {
              <tr>
                <th scope="row"><app-skeleton [width]="row" /></th>
                @for (cell of dummy; track $index) {
                  <td class="cell dummy"><app-skeleton shape="block" height="5.5rem" /></td>
                }
              </tr>
            }
          </tbody>
        </table>
        <p class="legend">🟩 Common · 🟨 Uncommon · 🟥 Rare · 💎 Very rare · ⬜ Empty</p>
        <p class="cta"><app-skeleton shape="block" width="10rem" height="44px" /></p>
      </app-skeleton-region>
    }
  `,
  styles: `
    h2 { margin: 0 0 0.5rem; font-size: 1.2rem; }
    .score strong { font-size: 1.5rem; }
    .grid { border-collapse: collapse; table-layout: fixed; width: 100%; max-width: 32rem; margin: 0.75rem 0; }
    .grid th { font-size: 0.8rem; font-weight: 600; padding: 0.25rem; vertical-align: bottom; }
    .grid tbody th { text-align: left; vertical-align: middle; width: 6.5rem; }
    .cell { border: 1px solid var(--fg); height: 5.5rem; text-align: center; vertical-align: middle; position: relative;
      color: white; overflow: hidden; padding: 0; }
    .cell.dummy { border-color: var(--line); }
    .cell.dummy .skeleton { border-radius: 0; }
    .cell.empty { background: var(--surface); color: var(--muted); }
    .cell.Common { background: #2e9e44; }
    .cell.Uncommon { background: #d9a400; }
    .cell.Rare { background: #d03030; }
    .cell.VeryRare { background: #3a6ff0; }
    .cell img { position: absolute; inset: 0; width: 100%; height: 100%; object-fit: cover; opacity: 0.35; }
    .title { position: relative; display: block; font-size: 0.7rem; padding: 0 0.2rem; }
    .points, .dash { position: relative; font-weight: 700; font-size: 1.3rem; }
    .legend, .note { font-size: 0.85rem; color: var(--muted); }
    .cta { display: flex; flex-wrap: wrap; align-items: center; gap: 0.5rem 1rem; }
    .button { display: inline-flex; align-items: center; min-height: 44px; padding: 0 1rem; background: var(--fg);
      color: var(--bg); text-decoration: none; border: 1px solid var(--fg); }
  `,
})
export class SharedResultPage {
  private readonly api = inject(ApiService);
  private readonly title = inject(Title);
  protected readonly titles = inject(TitleService);

  /** The share id from the link. */
  readonly id = input.required<string>();

  readonly result = signal<SharedResultDto | null>(null);
  readonly problem = signal<string | null>(null);
  /** Header widths of the stand-in 3×3 grid. */
  protected readonly dummy = ['70%', '55%', '65%'];

  readonly heading = computed(() => {
    const r = this.result();
    if (!r) return '';
    return `${r.playerName ?? 'Someone'} ${r.gaveUp ? 'played' : 'finished'} Anime Grid ${r.date?.toString() ?? ''}`;
  });

  constructor() {
    effect(() => void this.load(this.id()));
  }

  private async load(id: string): Promise<void> {
    this.result.set(null);
    this.problem.set(null);
    try {
      this.result.set(await this.api.sharedResult(id));
      this.title.setTitle(`${this.heading()} · Anime Grid`);
    } catch (e) {
      this.problem.set(errorMessage(e));
    }
  }

  protected rowCells(row: number): SharedCellDto[] {
    const r = this.result();
    const size = r?.size ?? 0;
    const cells = [...(r?.cells ?? [])].sort((a, b) => (a.index ?? 0) - (b.index ?? 0));
    return cells.slice(row * size, row * size + size);
  }

  /** Kiota turns a JSON null object into an empty object, so check the id. */
  protected anime(cell: SharedCellDto) {
    return cell.anime?.id != null ? cell.anime : null;
  }

  protected cellLabel(cell: SharedCellDto): string {
    if (cell.score == null) return 'Empty';
    const tier = `${emojiFor(cell.tier)} ${tierLabel[cell.tier ?? ''] ?? ''}, ${cell.score} points`;
    const anime = this.anime(cell);
    return anime ? `${this.titles.display(anime)}: ${tier}` : tier;
  }

  protected count(n: number | null | undefined, one: string, many = one + 's'): string {
    const value = n ?? 0;
    return `${value} ${value === 1 ? one : many}`;
  }
}
