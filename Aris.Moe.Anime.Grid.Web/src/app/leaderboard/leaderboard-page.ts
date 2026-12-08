import { ChangeDetectionStrategy, Component, OnInit, inject, signal } from '@angular/core';
import { DatePipe } from '@angular/common';
import { RouterLink } from '@angular/router';
import { LeaderboardDto, LeaderboardPeriod, LeaderboardPeriodObject } from '../api/models';
import { AccountStore } from '../core/account.store';
import { ApiService, errorMessage } from '../core/api.service';

const periods: { value: LeaderboardPeriod; label: string }[] = [
  { value: LeaderboardPeriodObject.Day, label: 'Today' },
  { value: LeaderboardPeriodObject.Week, label: '7 days' },
  { value: LeaderboardPeriodObject.Month, label: '30 days' },
];

@Component({
  selector: 'app-leaderboard-page',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [DatePipe, RouterLink],
  template: `
    <h2>Leaderboard</h2>
    <div class="tabs" role="tablist" aria-label="Period">
      @for (p of periods; track p.value) {
        <button type="button" role="tab" [attr.aria-selected]="period() === p.value" (click)="load(p.value)">
          {{ p.label }}
        </button>
      }
    </div>

    @if (board(); as b) {
      <p class="note">
        @if (b.from?.toString() === b.to?.toString()) {
          Puzzle of {{ b.to?.toString() | date: 'longDate' }}.
        } @else {
          Daily puzzles from {{ b.from?.toString() | date: 'mediumDate' }} to {{ b.to?.toString() | date: 'mediumDate' }}, scores added up.
        }
        {{ b.totalPlayers }} {{ b.totalPlayers === 1 ? 'player' : 'players' }}.
      </p>
      @if (b.lines?.length) {
        <table>
          <thead>
            <tr>
              <th scope="col">#</th>
              <th scope="col">Player</th>
              <th scope="col" class="num">Score</th>
              <th scope="col" class="num">Guesses</th>
              @if (period() !== 'Day') {
                <th scope="col" class="num">Played</th>
              }
            </tr>
          </thead>
          <tbody>
            @for (line of b.lines; track $index) {
              <tr [class.me]="line.isMe">
                <td>{{ line.rank }}</td>
                <td>{{ line.displayName }}@if (line.isMe) { <span class="note you">(you)</span> }</td>
                <td class="num">{{ line.score }}</td>
                <td class="num">{{ line.guessCount }}</td>
                @if (period() !== 'Day') {
                  <td class="num">{{ line.played }}</td>
                }
              </tr>
            }
            @if (b.me && !onPage(b)) {
              <tr class="gap"><td colspan="5">…</td></tr>
              <tr class="me">
                <td>{{ b.me.rank }}</td>
                <td>{{ b.me.displayName }} <span class="note you">(you)</span></td>
                <td class="num">{{ b.me.score }}</td>
                <td class="num">{{ b.me.guessCount }}</td>
                @if (period() !== 'Day') {
                  <td class="num">{{ b.me.played }}</td>
                }
              </tr>
            }
          </tbody>
        </table>
      } @else {
        <p>Nobody has finished yet. <a routerLink="/">Be the first</a>.</p>
      }
      @if (!signedIn()) {
        <p class="note">Only players with an account are listed. <a routerLink="/signin">Sign in</a> to join; your games so far come along.</p>
      }
      <p class="note">Higher score is better; ties go to fewer guesses, then to whoever finished first.</p>
    } @else if (error()) {
      <p role="alert">{{ error() }}</p>
    } @else {
      <p>Loading…</p>
    }
  `,
  styles: `
    .tabs { display: flex; gap: 0.5rem; margin-bottom: 0.75rem; }
    .tabs button { font: inherit; padding: 0.3rem 0.75rem; border: 1px solid var(--fg); background: var(--bg); cursor: pointer; }
    .tabs button[aria-selected='true'] { background: var(--fg); color: var(--bg); }
    table { border-collapse: collapse; width: 100%; max-width: 36rem; }
    th, td { border-bottom: 1px solid var(--line); padding: 0.3rem 0.5rem; text-align: left; }
    .num { text-align: right; }
    tr.me { font-weight: 600; background: var(--surface); }
    tr.gap td { text-align: center; border: none; }
    .you { margin-left: 0.35em; }
    .note { font-size: 0.85rem; color: var(--muted); }
  `,
})
export class LeaderboardPage implements OnInit {
  private readonly api = inject(ApiService);
  private readonly store = inject(AccountStore);

  readonly periods = periods;
  readonly period = signal<LeaderboardPeriod>(LeaderboardPeriodObject.Day);
  readonly board = signal<LeaderboardDto | null>(null);
  readonly error = signal<string | null>(null);
  readonly signedIn = () => this.store.account()?.signedIn === true;

  ngOnInit(): void {
    void this.store.refresh();
    void this.load(LeaderboardPeriodObject.Day);
  }

  async load(period: LeaderboardPeriod): Promise<void> {
    this.period.set(period);
    this.board.set(null);
    this.error.set(null);
    try {
      this.board.set(await this.api.leaderboard(period));
    } catch (e) {
      this.error.set(errorMessage(e));
    }
  }

  onPage(board: LeaderboardDto): boolean {
    return board.lines?.some((l) => l.isMe) ?? false;
  }
}
