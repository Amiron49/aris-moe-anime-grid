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
 * Numbers follow the backend: cells score 0 to 100 by obscurity, tiers start at 40, 70 and 90.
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

      <p>
        Every day there's one new grid, the same for everyone. Each cell sits under a <strong>column</strong> clue and
        next to a <strong>row</strong> clue. Tap a cell and name an anime that fits <strong>both</strong>.
      </p>

      <h3>The clues</h3>
      <ul>
        <li><strong>Tag</strong>, <strong>Studio</strong> or <strong>Producer</strong>: what the anime databases list for it.</li>
        <li><strong>Released in the 2000s</strong>: the decade it first aired.</li>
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
        Each cell scores 0 to 100 points depending on how <strong>obscure</strong> your anime is, measured by how many
        people follow it on AniList. Hugely popular picks score little; hidden gems score a lot. A full grid is worth
        up to 900.
      </p>
      <p class="tiers">
        🟩 Common, under 40 · 🟨 Uncommon, 40+ · 🟥 Rare, 70+ · 💎 Very rare, 90+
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

      <button type="button" class="primary" (click)="close()">Got it</button>
    </div>
  `,
  styles: `
    :host { position: fixed; inset: 0; z-index: 20; display: flex; align-items: center; justify-content: center; }
    .backdrop { position: absolute; inset: 0; background: rgba(0, 0, 0, 0.5); }
    .dialog { position: relative; width: min(36rem, calc(100vw - 1rem)); max-height: calc(100vh - 1rem); overflow: auto;
      background: var(--bg); color: var(--fg); border: 1px solid var(--fg); padding: 0.75rem 1rem; box-sizing: border-box; }
    .dialog:focus { outline: none; }
    .head { display: flex; justify-content: space-between; align-items: center; }
    h2 { margin: 0; font-size: 1.2rem; }
    h3 { font-size: 1rem; margin: 1rem 0 0.25rem; }
    ul { padding-left: 1.2rem; margin: 0.25rem 0; }
    li { margin: 0.15rem 0; }
    .note { font-size: 0.85rem; color: var(--muted); }
    .q { display: inline-flex; align-items: center; justify-content: center; width: 1.1rem; height: 1.1rem;
      border: 1px solid var(--fg); border-radius: 50%; font-size: 0.7rem; }
    .tiers { font-size: 0.9rem; }
    .close { min-width: 44px; min-height: 44px; border: 1px solid var(--fg); background: var(--bg); color: var(--fg);
      cursor: pointer; font: inherit; }
    .primary { margin-top: 0.75rem; min-height: 44px; padding: 0 1.25rem; font: inherit; border: 1px solid var(--fg);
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
