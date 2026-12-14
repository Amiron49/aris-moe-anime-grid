import { ChangeDetectionStrategy, Component, OnInit, inject, signal } from '@angular/core';
import { DatePipe } from '@angular/common';
import { RouterLink } from '@angular/router';
import { NerfLevel, NerfVoteDto, NerfVotesDto } from '../api/models';
import { ApiService, errorMessage } from '../core/api.service';
import { Skeleton, SkeletonRegion } from '../shared/skeleton';
import { ClueMatchCounts, NERF_CHOICES, nerfLabel } from './nerf-levels';

/**
 * Community votes on clues that show up too often. Players with an account vote on how much less often a clue should
 * appear in new grids; the counts stay hidden until a vote closes.
 */
@Component({
  selector: 'app-votes-page',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [DatePipe, RouterLink, Skeleton, SkeletonRegion, ClueMatchCounts],
  template: `
    <h2>Votes</h2>
    <p class="note">
      Is a clue showing up too often? Vote on how much less likely it should be in new grids. The result is the middle
      vote: half of the voters wanted at least that much, half at most. Counts stay hidden until a vote closes.
    </p>

    @if (problem()) {
      <p class="problem" role="alert">{{ problem() }}</p>
    }

    @if (votes(); as v) {
      @if (!v.canVote) {
        <p class="note"><a routerLink="/signin">Sign in</a> with an account to vote.</p>
      }

      <h3>Open</h3>
      @for (vote of v.open ?? []; track vote.id) {
        <article class="vote">
          <h4>{{ vote.label }}</h4>
          <p class="note">{{ vote.description }}</p>
          <app-clue-match-counts [counts]="vote.matchCounts" />
          <p class="note">
            {{ vote.totalVotes }} {{ vote.totalVotes === 1 ? 'vote' : 'votes' }} so far.
            @if (vote.endsAt) {
              Closes {{ vote.endsAt | date: 'medium' }}.
            }
          </p>
          <fieldset [disabled]="!v.canVote || busy() === vote.id">
            <legend>Your vote</legend>
            @for (choice of choices; track choice.level) {
              <label>
                <input
                  type="radio"
                  [name]="'vote-' + vote.id"
                  [checked]="vote.myVote === choice.level"
                  (change)="cast(vote, choice.level)" />
                {{ choice.label }}
              </label>
            }
          </fieldset>
          @if (saved() === vote.id) {
            <p class="note" role="status">Vote saved. You can change it until the vote closes.</p>
          }
        </article>
      } @empty {
        <p class="note">No vote is open right now.</p>
      }

      @if (v.closed?.length) {
        <h3>Closed</h3>
        @for (vote of v.closed ?? []; track vote.id) {
          <article class="vote">
            <h4>{{ vote.label }}: {{ resultText(vote) }}</h4>
            <p class="note">
              Closed {{ vote.closedAt | date: 'mediumDate' }} with {{ vote.totalVotes }}
              {{ vote.totalVotes === 1 ? 'vote' : 'votes' }}.
              @if (vote.myVote) {
                You voted "{{ label(vote.myVote) }}".
              }
            </p>
            <app-clue-match-counts [counts]="vote.matchCounts" />
            @if (vote.totalVotes) {
              <ul class="tally">
                @for (c of vote.counts ?? []; track c.level) {
                  <li>
                    <span>{{ label(c.level) }}</span>
                    <span class="bar" [style.width.%]="(100 * (c.votes ?? 0)) / (vote.totalVotes || 1)"></span>
                    <span class="num">{{ c.votes }}</span>
                  </li>
                }
              </ul>
            }
          </article>
        }
      }
    } @else if (!problem()) {
      <app-skeleton-region label="Loading votes…">
        <app-skeleton shape="block" height="10rem" />
      </app-skeleton-region>
    }
  `,
  styles: `
    .note { font-size: 0.85rem; color: var(--muted); max-width: 44rem; }
    h3 { font-size: 1rem; margin: 1.5rem 0 0.5rem; }
    h4 { margin: 0 0 0.25rem; font-size: 1rem; }
    .vote { border: 1px solid var(--fg); padding: 0.75rem; margin-bottom: 0.75rem; max-width: 44rem; }
    fieldset { border: none; padding: 0; margin: 0.5rem 0 0; display: flex; flex-wrap: wrap; gap: 0.35rem 1rem; }
    legend { font-weight: 600; margin-bottom: 0.25rem; padding: 0; }
    label { display: inline-flex; align-items: center; gap: 0.3rem; cursor: pointer; }
    fieldset:disabled label { cursor: default; opacity: 0.6; }
    .tally { list-style: none; padding: 0; margin: 0.5rem 0 0; font-size: 0.85rem; }
    .tally li { display: grid; grid-template-columns: 9rem 1fr 2.5rem; gap: 0.5rem; align-items: center; }
    .bar { display: block; height: 0.6rem; background: var(--fg); min-width: 1px; }
    .num { text-align: right; }
    .problem { border: 2px solid var(--danger); padding: 0.5rem; }
  `,
})
export class VotesPage implements OnInit {
  private readonly api = inject(ApiService);

  readonly choices = NERF_CHOICES;
  readonly votes = signal<NerfVotesDto | null>(null);
  readonly problem = signal<string | null>(null);
  readonly busy = signal<string | null>(null);
  readonly saved = signal<string | null>(null);

  async ngOnInit(): Promise<void> {
    await this.load();
  }

  label(level: NerfLevel | null | undefined): string {
    return nerfLabel(level);
  }

  resultText(vote: NerfVoteDto): string {
    if (!vote.result || vote.result === 'ChangeNothing') return 'no change';
    if (vote.result === 'Ban') return 'banned';
    return `${vote.resultPercentLess}% less likely`;
  }

  async cast(vote: NerfVoteDto, level: NerfLevel): Promise<void> {
    if (!vote.id) return;
    this.busy.set(vote.id);
    this.problem.set(null);
    this.saved.set(null);
    try {
      await this.api.castVote(vote.id, level);
      this.saved.set(vote.id);
      await this.load();
    } catch (e) {
      this.problem.set(errorMessage(e));
      await this.load();
    } finally {
      this.busy.set(null);
    }
  }

  private async load(): Promise<void> {
    try {
      this.votes.set(await this.api.votes());
    } catch (e) {
      this.problem.set(errorMessage(e));
    }
  }
}
