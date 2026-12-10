import { ChangeDetectionStrategy, Component, DestroyRef, OnInit, inject, signal } from '@angular/core';
import { DatePipe, DecimalPipe } from '@angular/common';
import { ScoreRecalculationStatusDto } from '../api/models';
import { ApiService, errorMessage } from '../core/api.service';

/** How often the status is fetched while a recalculation runs. */
export const RECALCULATION_POLL_MS = 2000;

/**
 * Recalculates every stored cell score with the current formula and popularity, for after a scoring change. The server
 * does it in the background in small batches; this shows its progress.
 */
@Component({
  selector: 'app-admin-score-recalculation',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [DatePipe, DecimalPipe],
  template: `
    <section>
      <h3>Scores</h3>
      <p class="note">
        Cell scores are saved when a guess is made. After changing the scoring, recalculate them so older grids,
        leaderboards and stats use the new numbers. Anime outside the AniList top list are looked up one by one, so this
        can take a while.
      </p>
      <button type="button" (click)="start()" [disabled]="busy() || status()?.state === 'Running'">
        Recalculate all scores
      </button>
      @if (status(); as s) {
        @switch (s.state) {
          @case ('Running') {
            <p role="status">
              Running: {{ s.animeDone | number }} of {{ s.animeTotal | number }} anime,
              {{ s.entriesChanged | number }} cells changed so far.
            </p>
          }
          @case ('Finished') {
            <p role="status">
              Finished {{ s.finishedAt | date: 'medium' }}: {{ s.entriesChanged | number }} cells changed across
              {{ s.animeTotal | number }} anime.
              @if (s.animeSkipped) {
                {{ s.animeSkipped | number }} anime were left as they were (AniList didn't answer, or the anime is gone).
              }
            </p>
          }
          @case ('Failed') {
            <p role="alert">Failed {{ s.finishedAt | date: 'medium' }}: {{ s.errorEscaped }}</p>
          }
        }
      }
      @if (problem()) {
        <p role="alert">{{ problem() }}</p>
      }
    </section>
  `,
  styles: `
    section { margin-bottom: 1.5rem; }
    h3 { font-size: 1rem; margin: 0 0 0.5rem; }
    .note { font-size: 0.85rem; color: var(--muted); max-width: 44rem; }
  `,
})
export class AdminScoreRecalculation implements OnInit {
  private readonly api = inject(ApiService);
  private timer: ReturnType<typeof setTimeout> | undefined;

  readonly status = signal<ScoreRecalculationStatusDto | null>(null);
  readonly problem = signal<string | null>(null);
  readonly busy = signal(false);

  constructor() {
    inject(DestroyRef).onDestroy(() => clearTimeout(this.timer));
  }

  async ngOnInit(): Promise<void> {
    await this.refresh();
  }

  async start(): Promise<void> {
    this.busy.set(true);
    this.problem.set(null);
    try {
      this.show(await this.api.startScoreRecalculation());
    } catch (e) {
      this.problem.set(errorMessage(e));
      await this.refresh();
    } finally {
      this.busy.set(false);
    }
  }

  private async refresh(): Promise<void> {
    try {
      this.show(await this.api.scoreRecalculation());
    } catch (e) {
      this.problem.set(errorMessage(e));
    }
  }

  private show(status: ScoreRecalculationStatusDto): void {
    this.status.set(status);
    clearTimeout(this.timer);
    if (status.state === 'Running') this.timer = setTimeout(() => this.refresh(), RECALCULATION_POLL_MS);
  }
}
