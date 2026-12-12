import { ChangeDetectionStrategy, Component, ElementRef, Injectable, afterNextRender, inject, signal, viewChild } from '@angular/core';
import { RouterLink } from '@angular/router';

/** Whether the How to play dialog is open. Opened from the header and from the grid page. */
@Injectable({ providedIn: 'root' })
export class HowToPlay {
  readonly open = signal(false);

  show(): void {
    this.open.set(true);
  }

  hide(): void {
    this.open.set(false);
  }
}

/**
 * The rules in short: what fits a cell, what counts as a mistake, how scoring works and when the next grid comes.
 * Numbers follow the backend: cells score 25 to 75 by obscurity (Scoring:MinCellScore/MaxCellScore),
 * tiers start at 45, 60 and 70 points (rarity 40, 70 and 90).
 */
@Component({
  selector: 'app-how-to-play',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [RouterLink],
  host: { '(document:keydown.escape)': 'close()' },
  template: `
    <div class="backdrop" (click)="close()"></div>
    <div class="dialog" role="dialog" aria-modal="true" aria-labelledby="how-title" tabindex="-1" #dialog>
      <div class="head">
        <h2 id="how-title">How to play</h2>
        <button type="button" class="close" (click)="close()" aria-label="Close">✕</button>
      </div>

      <div class="body">
        <p>
          Every day there's one new grid, the same for everyone. Each cell sits under a <strong>column</strong> clue and
          next to a <strong>row</strong> clue. Tap a cell and name an anime that fits <strong>both</strong>.
        </p>

        <h3>The clues</h3>
        <ul>
          <li><strong>Tag</strong>, <strong>Studio</strong> or <strong>Producer</strong>: what the anime databases list for it.</li>
          <li><strong>Released in the 2000s</strong>, <strong>Released before 2000</strong>: when it first aired.</li>
          <li><strong>Based on a manga</strong>, <strong>Movie</strong>: where it comes from and its format.</li>
          <li><strong>One cour (9–14 episodes)</strong>, <strong>Long-runner (50+ episodes)</strong>: episodes of that entry. Each season counts on its own.</li>
          <li><strong>Top 1000 rated</strong>, <strong>Rated 8+</strong>, <strong>Top 500 most popular</strong>, <strong>Outside the top 500 most popular</strong>: ratings, and popularity from this week's AniList ranking.</li>
          <li><strong>One-word title</strong>, <strong>Title has a number</strong>, <strong>Title starts with K</strong>: the title as the search shows it.</li>
        </ul>
        <p class="note">Not sure what a clue means? Press the <span class="q">?</span> next to it.</p>

        <h3>Guesses</h3>
        <ul>
          <li>A right answer locks the cell. It can't be changed afterwards, so choose well.</li>
          <li>Each anime can only be used once per grid.</li>
          <li>A wrong answer counts as a mistake. There's no limit, so keep trying.</li>
          <li>Stuck? <strong>Give up</strong> ends the round. Empty cells score nothing.</li>
        </ul>

        <h3>Scoring</h3>
        <p>
          Each right answer scores 25 to 75 points depending on how <strong>obscure</strong> your anime is, measured by
          how many people follow it on AniList. Hugely popular picks still get 25; hidden gems get up to 75. A full grid
          is worth up to 675.
        </p>
        <p class="tiers">
          🟩 Common, under 45 · 🟨 Uncommon, 45+ · 🟥 Rare, 60+ · 💎 Very rare, 70+
        </p>
        <p>
          Mistakes don't take points away, but on the <a routerLink="/leaderboard" (click)="close()">leaderboard</a>
          fewer guesses win a tie.
        </p>

        <h3>Every day</h3>
        <p>
          A new grid comes out at midnight UTC; the countdown above the grid shows how long to go. Missed one? Older grids
          are in the <a routerLink="/archive" (click)="close()">archive</a>. When you're done, share your result: it
          shows your rarity colours, never your answers.
        </p>
      </div>

      <div class="foot">
        <button type="button" class="primary" (click)="close()">Got it</button>
      </div>
    </div>
  `,
  styles: `
    /* Fit the visible viewport on phones: dvh follows the browser's toolbars (vh is the largest size and runs behind
       them), and the safe-area insets keep clear of notches. The header and footer stay put, only the body scrolls. */
    :host { position: fixed; inset: 0; z-index: 20; display: flex; align-items: center; justify-content: center;
      padding: max(0.5rem, env(safe-area-inset-top)) max(0.5rem, env(safe-area-inset-right))
        max(0.5rem, env(safe-area-inset-bottom)) max(0.5rem, env(safe-area-inset-left));
      box-sizing: border-box; }
    .backdrop { position: absolute; inset: 0; background: rgba(0, 0, 0, 0.5); }
    .dialog { position: relative; width: min(36rem, 100%); max-height: 100%; display: flex; flex-direction: column;
      background: var(--bg); color: var(--fg); border: 1px solid var(--fg); box-sizing: border-box; }
    .head { flex: none; display: flex; justify-content: space-between; align-items: center;
      padding: 0.75rem 1rem 0.5rem; border-bottom: 1px solid var(--line); }
    .body { flex: 1 1 auto; min-height: 0; overflow-y: auto; overscroll-behavior: contain; padding: 0 1rem 0.75rem; }
    .foot { flex: none; padding: 0.5rem 1rem 0.75rem; border-top: 1px solid var(--line); }
    .dialog:focus { outline: none; }
    h2 { margin: 0; font-size: 1.2rem; }
    h3 { font-size: 1rem; margin: 1rem 0 0.25rem; }
    ul { padding-left: 1.2rem; margin: 0.25rem 0; }
    li { margin: 0.15rem 0; }
    .note { font-size: 0.85rem; color: var(--muted); }
    .q { display: inline-flex; align-items: center; justify-content: center; width: 1.1rem; height: 1.1rem;
      border: 1px solid var(--fg); border-radius: 50%; font-size: 0.7rem; }
    .tiers { font-size: 0.9rem; }
    .close { min-width: 2.75rem; min-height: 2.75rem; border: 1px solid var(--fg); background: var(--bg); color: var(--fg);
      cursor: pointer; font: inherit; }
    .primary { min-height: 2.75rem; padding: 0 1.25rem; font: inherit; border: 1px solid var(--fg);
      background: var(--fg); color: var(--bg); cursor: pointer; }
  `,
})
export class HowToPlayDialog {
  private readonly howToPlay = inject(HowToPlay);
  private readonly dialog = viewChild<ElementRef<HTMLElement>>('dialog');

  constructor() {
    afterNextRender(() => this.dialog()?.nativeElement.focus());
  }

  close(): void {
    this.howToPlay.hide();
  }
}
