import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { DecimalPipe, PercentPipe } from '@angular/common';
import { RouterLink } from '@angular/router';
import { PlayerStatsDto } from '../api/models';
import { ApiService, errorMessage } from '../core/api.service';
import { tierEmoji, tierLabel } from '../core/tiers';

@Component({
  selector: 'app-stats-page',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [DecimalPipe, PercentPipe, RouterLink],
  template: `
    <h2>Your stats</h2>
    @if (stats(); as s) {
      @if (s.played) {
        <dl class="numbers">
          <div><dt>Played</dt><dd>{{ s.played }}</dd></div>
          <div><dt>Finished</dt><dd>{{ s.completionRate | percent }}</dd></div>
          <div><dt>Current streak</dt><dd>{{ s.currentStreak }}</dd></div>
          <div><dt>Best streak</dt><dd>{{ s.bestStreak }}</dd></div>
          <div><dt>Average score</dt><dd>{{ s.averageScore | number: '1.0-0' }}</dd></div>
          <div><dt>Best score</dt><dd>{{ s.bestScore }}</dd></div>
          <div><dt>Average guesses</dt><dd>{{ s.averageGuesses | number: '1.0-1' }}</dd></div>
        </dl>
        <h3>Answers by rarity</h3>
        <table class="tiers">
          <tbody>
            @for (tier of tiers; track tier) {
              <tr>
                <th scope="row">{{ emoji[tier] }} {{ label[tier] }}</th>
                <td>{{ count(s, tier) }}</td>
              </tr>
            }
          </tbody>
        </table>
        <p class="note">
          Only finished grids count. A streak is a run of days in a row with a finished grid; finishing an old puzzle
          from the <a routerLink="/archive">archive</a> can fill a gap.
        </p>
      } @else {
        <p>No finished grids yet. <a routerLink="/">Play today's grid</a>.</p>
      }
    } @else if (error()) {
      <p role="alert">{{ error() }}</p>
    } @else {
      <p>Loading…</p>
    }
  `,
  styles: `
    .numbers { display: grid; grid-template-columns: repeat(auto-fill, minmax(9rem, 1fr)); gap: 0.5rem; margin: 0; }
    .numbers div { border: 1px solid var(--fg); padding: 0.5rem; }
    dt { font-size: 0.8rem; }
    dd { margin: 0; font-size: 1.6rem; font-weight: 600; }
    .tiers { border-collapse: collapse; }
    .tiers th, .tiers td { border: 1px solid var(--fg); padding: 0.3rem 0.75rem; text-align: left; font-weight: normal; }
    .tiers td { text-align: right; min-width: 3rem; }
    .note { font-size: 0.85rem; color: var(--muted); }
  `,
})
export class StatsPage {
  private readonly api = inject(ApiService);

  protected readonly stats = signal<PlayerStatsDto | null>(null);
  protected readonly error = signal<string | null>(null);
  protected readonly tiers = ['Common', 'Uncommon', 'Rare', 'VeryRare'] as const;
  protected readonly emoji = tierEmoji;
  protected readonly label = tierLabel;

  constructor() {
    this.api.stats().then(
      (s) => this.stats.set(s),
      (e) => this.error.set(errorMessage(e)),
    );
  }

  protected count(stats: PlayerStatsDto, tier: (typeof this.tiers)[number]): number {
    const counts = stats.tierCounts;
    const key = (tier.charAt(0).toLowerCase() + tier.slice(1)) as 'common' | 'uncommon' | 'rare' | 'veryRare';
    return counts?.[key] ?? 0;
  }
}
