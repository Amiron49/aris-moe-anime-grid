import { NgTemplateOutlet } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, input, signal } from '@angular/core';
import { GridStateDto, RevealDto, RevealExampleDto } from '../api/models';
import { buildShareText, copyText, shareLink, shareText, unlistedLink } from '../core/share';
import { emojiFor, tierLabel } from '../core/tiers';
import { Skeleton, SkeletonRegion } from '../shared/skeleton';

/**
 * Shown once the round is over: score, guesses, tiers, the share button and some valid answers per cell.
 */
@Component({
  selector: 'app-result',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [NgTemplateOutlet, Skeleton, SkeletonRegion],
  template: `
    <ng-template #answer let-example>
      <li>
        @if (example.coverUrl) {
          <img [src]="example.coverUrl" alt="" loading="lazy" referrerpolicy="no-referrer" />
        }
        <span class="title">
          @if (sourceUrl(example); as url) {
            <a [href]="url" target="_blank" rel="noopener noreferrer">{{ example.title }}</a>
          } @else {
            {{ example.title }}
          }
          @if (example.malId && example.aniListId) {
            <span class="sources">
              <a [href]="malUrl(example.malId)" target="_blank" rel="noopener noreferrer"
                [attr.aria-label]="example.title + ' on MyAnimeList'">MAL</a>
            </span>
          }
        </span>
        <span class="tier">{{ emoji(example.tier) }} {{ label(example.tier) }} · {{ example.score }} {{ example.score === 1 ? 'pt' : 'pts' }}</span>
      </li>
    </ng-template>

    <section class="summary" aria-labelledby="result-title">
      <h2 id="result-title">{{ grid().gaveUp ? 'Round over' : 'Grid complete!' }}</h2>
      <p class="score">
        <strong>{{ grid().totalScore }}</strong> / {{ grid().maxScore }} points ·
        {{ grid().guessCount }} {{ grid().guessCount === 1 ? 'guess' : 'guesses' }}
        @if (grid().gaveUp) {
          (gave up)
        }
      </p>
      <pre class="emoji" aria-label="Your grid by rarity">{{ emojiRows() }}</pre>
      <div class="actions">
        <button type="button" class="share" (click)="share()">Share</button>
        @if (grid().shareId || grid().unlistedId) {
          <button type="button" class="copy" (click)="copyLink()">Copy link</button>
        }
      </div>
      @if (shareStatus()) {
        <span class="status" role="status">{{ shareStatus() }}</span>
      }
      <p class="legend">🟩 Common · 🟨 Uncommon · 🟥 Rare · 💎 Very rare · ⬜ Empty</p>
    </section>

    @if (reveal(); as reveal) {
      <section class="reveal" aria-labelledby="reveal-title">
        <h2 id="reveal-title">Possible answers</h2>
        <ol>
          @for (cell of reveal.cells; track cell.index) {
            <li>
              <h3>
                {{ columnLabel(cell.index ?? 0) }} × {{ rowLabel(cell.index ?? 0) }}
                <span class="count">{{ cell.possibleMatches }} possible</span>
              </h3>
              @if (worst(cell.examples).length && !best(cell.examples).length) {
                <p class="only">The only choices</p>
              }
              <ul>
                @for (example of worst(cell.examples); track example.id) {
                  <ng-container *ngTemplateOutlet="answer; context: { $implicit: example }" />
                }
                @if (best(cell.examples).length) {
                  <li class="divider">
                    <span class="line" aria-hidden="true"></span>
                    <span><span aria-hidden="true">↑ </span>Worst<span class="visually-hidden"> picks above, the best-known</span></span>
                    <span aria-hidden="true">·</span>
                    <span>Best<span class="visually-hidden"> picks below, the most obscure</span><span aria-hidden="true"> ↓</span></span>
                    <span class="line" aria-hidden="true"></span>
                  </li>
                }
                @for (example of best(cell.examples); track example.id) {
                  <ng-container *ngTemplateOutlet="answer; context: { $implicit: example }" />
                }
              </ul>
            </li>
          }
        </ol>
      </section>
    } @else if (revealError()) {
      <p>{{ revealError() }}</p>
    } @else {
      <app-skeleton-region class="reveal" label="Loading possible answers…">
        <h2>Possible answers</h2>
        <ol>
          @for (cell of dummyCells(); track $index) {
            <li>
              <h3><app-skeleton width="14em" /></h3>
              <ul>
                @for (example of [1, 2, 3]; track example) {
                  <li>
                    <app-skeleton shape="image" width="1.75rem" height="2.5rem" />
                    <span class="title"><app-skeleton [width]="example === 2 ? '55%' : '70%'" /></span>
                    <app-skeleton class="tier" width="5em" />
                  </li>
                }
              </ul>
            </li>
          }
        </ol>
      </app-skeleton-region>
    }
  `,
  styles: `
    :host { display: block; margin-top: 1rem; }
    .summary { border: 1px solid var(--fg); padding: 0.75rem; }
    h2 { margin: 0 0 0.5rem; font-size: 1.2rem; }
    .score strong { font-size: 1.5rem; }
    .emoji { font-size: 1.4rem; line-height: 1.2; margin: 0.5rem 0; font-family: inherit; }
    .share { min-height: 2.75rem; min-width: 8rem; font: inherit; border: 1px solid var(--fg); background: var(--fg); color: var(--bg); cursor: pointer; }
    .actions { display: flex; flex-wrap: wrap; gap: 0.5rem; }
    .copy { min-height: 2.75rem; font: inherit; border: 1px solid var(--fg); background: var(--bg); color: var(--fg); cursor: pointer;
      padding: 0 0.75rem; }
    .status { display: inline-block; margin-top: 0.35rem; }
    .legend { font-size: 0.8rem; color: var(--muted); }
    .reveal ol { list-style: none; padding: 0; margin: 0; }
    .reveal ol > li { border-top: 1px solid var(--fg); padding: 0.5rem 0; }
    h3 { font-size: 0.95rem; margin: 0 0 0.25rem; }
    .count { font-weight: normal; color: var(--muted); margin-left: 0.25rem; }
    .reveal ul { list-style: none; padding: 0; margin: 0; }
    .reveal ul li { display: flex; align-items: center; gap: 0.5rem; padding: 0.125rem 0; }
    .reveal img { width: 1.75rem; height: 2.5rem; object-fit: cover; }
    .reveal ul li .title { flex: 1; }
    .title a { color: inherit; }
    .sources { font-size: 0.75rem; margin-left: 0.35rem; white-space: nowrap; }
    .sources a { color: var(--muted); }
    /* On phones the title alone opens the anime's page, no second choice. */
    @media (max-width: 36rem), (pointer: coarse) { .sources { display: none; } }
    .tier { font-size: 0.8rem; white-space: nowrap; font-variant-numeric: tabular-nums; }
    .only { font-size: 0.8rem; color: var(--muted); margin: 0 0 0.25rem; }
    .reveal ul li.divider { gap: 0.5rem; padding: 0.3rem 0; font-size: 0.8rem; color: var(--muted); }
    .divider .line { flex: 1; border-top: 1px dashed var(--muted); }
  `,
})
export class ResultComponent {
  readonly grid = input.required<GridStateDto>();
  readonly reveal = input<RevealDto | null>(null);
  readonly revealError = input<string | null>(null);

  protected readonly shareStatus = signal('');
  protected readonly emojiRows = computed(() => {
    const lines = buildShareText(this.grid()).split('\n');
    return lines.slice(1, 1 + (this.grid().size ?? 0)).join('\n');
  });

  /** One stand-in per cell while the answers load. */
  protected readonly dummyCells = computed(() => Array.from({ length: (this.grid().size ?? 3) ** 2 }));

  protected emoji = emojiFor;

  /** The anime's AniList page, or its MyAnimeList page if it has no AniList ID. */
  protected sourceUrl(example: RevealExampleDto): string | null {
    if (example.aniListId) return `https://anilist.co/anime/${example.aniListId}`;
    if (example.malId) return this.malUrl(example.malId);
    return null;
  }

  protected malUrl(id: number): string {
    return `https://myanimelist.net/anime/${id}`;
  }

  /** The best-known answers (the lowest scores), or every answer when the cell has only a few. */
  protected worst(examples: RevealExampleDto[] | null | undefined): RevealExampleDto[] {
    return (examples ?? []).filter((e) => !e.obscure);
  }

  /** The most obscure answers (the highest scores). Empty when the cell has only a few answers. */
  protected best(examples: RevealExampleDto[] | null | undefined): RevealExampleDto[] {
    return (examples ?? []).filter((e) => e.obscure);
  }
  protected label(tier: string | null | undefined): string {
    return tierLabel[tier ?? ''] ?? '';
  }

  protected columnLabel(index: number): string {
    const size = this.grid().size ?? 1;
    return this.grid().columns?.[index % size]?.label ?? '';
  }

  protected rowLabel(index: number): string {
    const size = this.grid().size ?? 1;
    return this.grid().rows?.[Math.floor(index / size)]?.label ?? '';
  }

  protected async share(): Promise<void> {
    const result = await shareText(buildShareText(this.grid()));
    this.shareStatus.set(result === 'copied' ? 'Copied' : result === 'shared' ? '' : 'Could not share');
  }

  protected async copyLink(): Promise<void> {
    const unlisted = this.grid().unlistedId;
    if (unlisted) {
      // An unlisted grid has no result page; its link lets others play the same grid.
      const copied = await copyText(unlistedLink(unlisted));
      this.shareStatus.set(copied ? 'Link copied. Anyone with it can play this grid.' : 'Could not copy');
      return;
    }
    const id = this.grid().shareId;
    if (!id) return;
    const copied = await copyText(shareLink(id));
    this.shareStatus.set(copied ? 'Link copied. It shows your result without spoilers.' : 'Could not copy');
  }
}
