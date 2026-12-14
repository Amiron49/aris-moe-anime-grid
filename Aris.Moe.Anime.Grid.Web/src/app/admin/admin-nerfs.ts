import { ChangeDetectionStrategy, Component, OnInit, inject, signal } from '@angular/core';
import { DatePipe } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { AdminNerfClueDto, AdminNerfDto, NerfVoteDto } from '../api/models';
import { ApiService, errorMessage } from '../core/api.service';
import { ClueMatchCounts, nerfLabel } from '../votes/nerf-levels';

/**
 * Nerfs make a clue show up less often in new grids: before each generation the clue sits out with the nerf's chance
 * (100% bans it). Admins open community votes on a clue, or set and edit nerfs directly.
 */
@Component({
  selector: 'app-admin-nerfs',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [DatePipe, FormsModule, ClueMatchCounts],
  template: `
    @if (problem()) {
      <p class="problem" role="alert">{{ problem() }}</p>
    }

    <section>
      <h3>Find a clue</h3>
      <form class="row" (ngSubmit)="search()">
        <label for="clue-query" class="visually-hidden">Clue</label>
        <input id="clue-query" name="q" [(ngModel)]="query" placeholder="Part of a clue, like drama or MAPPA" />
        <button type="submit" [disabled]="busy()">Search</button>
      </form>
      @for (clue of clues(); track clue.identity) {
        <article class="item">
          <h4>{{ clue.label }}</h4>
          <p class="note">
            {{ clue.description }}
            @if (clue.percentLess != null) {
              <strong>Currently {{ percentText(clue.percentLess) }}.</strong>
            }
          </p>
          <app-clue-match-counts [counts]="clue.matchCounts" />
          @if (selected() === clue.identity) {
            <form class="row" (ngSubmit)="openVote(clue)">
              <label>
                Closes
                <input type="datetime-local" name="endsAt" [(ngModel)]="endsAt" />
              </label>
              <label><input type="checkbox" name="announce" [(ngModel)]="announce" /> Announce on Discord</label>
              <button type="submit" [disabled]="busy() || clue.hasOpenVote">Open vote</button>
            </form>
            <p class="note">Leave the end empty to close the vote by hand. Discord only posts in servers that opted in.</p>
            <form class="row" (ngSubmit)="setNerf(clue.identity!, percent)">
              <label>
                Nerf directly
                <input type="number" name="percent" min="0" max="100" [(ngModel)]="percent" class="pct" />
                % less likely
              </label>
              <button type="submit" [disabled]="busy()">Set</button>
            </form>
          } @else {
            <button type="button" (click)="select(clue)">
              {{ clue.hasOpenVote ? 'Vote open · set nerf' : 'Vote or nerf…' }}
            </button>
          }
        </article>
      } @empty {
        @if (searched()) {
          <p class="note">No clue the generator can pick matches that.</p>
        }
      }
    </section>

    <section>
      <h3>Votes</h3>
      <p class="note">
        Running tallies are hidden, also from admins, so they can't sway anyone. Turnout counts accounts seen in the last
        7 days.
        <label>
          <input type="checkbox" [ngModel]="reveal()" (ngModelChange)="toggleReveal($event)" />
          Reveal running tallies
        </label>
      </p>
      @for (vote of votes(); track vote.id) {
        <article class="item">
          <h4>{{ vote.isOpen ? vote.label : vote.label + ': ' + resultText(vote) }}</h4>
          <p class="note">
            @if (vote.isOpen) {
              Open since {{ vote.createdAt | date: 'medium' }}@if (vote.endsAt) {, closes {{ vote.endsAt | date: 'medium' }}}.
            } @else {
              Closed {{ vote.closedAt | date: 'medium' }}.
            }
            {{ vote.totalVotes }} {{ vote.totalVotes === 1 ? 'vote' : 'votes' }}.
            @if (vote.turnout; as t) {
              Turnout {{ t.percent }}%: {{ t.voted }} of {{ t.activeAccounts }} active accounts.
            }
            @if (vote.announce) {
              Announced on Discord.
            }
          </p>
          <app-clue-match-counts [counts]="vote.matchCounts" />
          @if (vote.counts) {
            <ul class="tally">
              @for (c of vote.counts; track c.level) {
                <li>{{ label(c.level) }}: {{ c.votes }}</li>
              }
            </ul>
          }
          <div class="row">
            @if (vote.isOpen) {
              <button type="button" [disabled]="busy()" (click)="closeVote(vote)">Close now</button>
            }
            <button type="button" [disabled]="busy()" (click)="deleteVote(vote)">Delete</button>
          </div>
        </article>
      } @empty {
        <p class="note">No votes yet. Find a clue above to open one.</p>
      }
    </section>

    <section>
      <h3>Active nerfs</h3>
      @if (nerfs().length) {
        <table>
          <thead>
            <tr>
              <th scope="col">Clue</th>
              <th scope="col">Less likely</th>
              <th scope="col">Set by</th>
              <th scope="col"></th>
            </tr>
          </thead>
          <tbody>
            @for (nerf of nerfs(); track nerf.id) {
              <tr>
                <td>
                  {{ nerf.label }}
                  @if (!nerf.isCandidate) {
                    <span class="note">(not generated at the moment anyway)</span>
                  }
                </td>
                <td>
                  <input
                    type="number"
                    min="0"
                    max="100"
                    class="pct"
                    [attr.aria-label]="'Percent less likely for ' + nerf.label"
                    [value]="nerf.percentLess"
                    #pct />
                  %
                  <button type="button" [disabled]="busy()" (click)="setNerf(nerf.identity!, +pct.value)">Save</button>
                </td>
                <td>{{ nerf.voteId ? 'Vote' : 'Admin' }}, {{ nerf.updatedAt | date: 'mediumDate' }}</td>
                <td><button type="button" [disabled]="busy()" (click)="deleteNerf(nerf)">Remove</button></td>
              </tr>
            }
          </tbody>
        </table>
      } @else {
        <p class="note">No active nerfs. Every clue shows up as often as its type's weight says.</p>
      }
    </section>
  `,
  styles: `
    section { margin-bottom: 1.5rem; }
    h3 { font-size: 1rem; margin: 0 0 0.5rem; }
    h4 { font-size: 1rem; margin: 0 0 0.25rem; }
    .note { font-size: 0.85rem; color: var(--muted); max-width: 44rem; }
    .row { display: flex; gap: 0.5rem; flex-wrap: wrap; align-items: center; margin: 0.35rem 0; }
    .item { border: 1px solid var(--fg); padding: 0.6rem 0.75rem; margin: 0.5rem 0; max-width: 44rem; }
    input { font: inherit; padding: 0.25rem 0.4rem; border: 1px solid var(--fg); }
    input[type='checkbox'] { padding: 0; }
    #clue-query { min-width: 16rem; }
    .pct { width: 4.5rem; }
    button { font: inherit; padding: 0.3rem 0.7rem; border: 1px solid var(--fg); background: var(--bg); cursor: pointer; }
    button:disabled { opacity: 0.5; cursor: default; }
    table { border-collapse: collapse; }
    th, td { text-align: left; padding: 0.3rem 0.6rem 0.3rem 0; border-bottom: 1px solid var(--muted); }
    .tally { margin: 0.25rem 0; padding-left: 1.2rem; font-size: 0.85rem; }
    .problem { border: 2px solid var(--danger); padding: 0.5rem; }
    .visually-hidden { position: absolute; width: 1px; height: 1px; overflow: hidden; clip: rect(0 0 0 0); }
  `,
})
export class AdminNerfs implements OnInit {
  private readonly api = inject(ApiService);

  readonly clues = signal<AdminNerfClueDto[]>([]);
  readonly votes = signal<NerfVoteDto[]>([]);
  readonly nerfs = signal<AdminNerfDto[]>([]);
  readonly selected = signal<string | null>(null);
  readonly searched = signal(false);
  readonly reveal = signal(false);
  readonly busy = signal(false);
  readonly problem = signal<string | null>(null);

  query = '';
  endsAt = '';
  announce = true;
  percent = 50;

  async ngOnInit(): Promise<void> {
    await this.run(async () => {
      const [votes, nerfs] = await Promise.all([this.api.adminVotes(), this.api.adminNerfs()]);
      this.votes.set(votes);
      this.nerfs.set(nerfs);
    });
  }

  label = nerfLabel;

  percentText(percent: number | null | undefined): string {
    return percent === 100 ? 'banned' : `${percent}% less likely`;
  }

  resultText(vote: NerfVoteDto): string {
    if (!vote.result || vote.result === 'ChangeNothing') return 'no change';
    return this.percentText(vote.resultPercentLess);
  }

  select(clue: AdminNerfClueDto): void {
    this.selected.set(clue.identity ?? null);
    this.percent = clue.percentLess ?? 50;
  }

  async search(): Promise<void> {
    await this.run(async () => {
      this.clues.set(await this.api.adminNerfClues(this.query));
      this.searched.set(true);
      this.selected.set(null);
    });
  }

  async toggleReveal(reveal: boolean): Promise<void> {
    this.reveal.set(reveal);
    await this.run(async () => this.votes.set(await this.api.adminVotes(reveal)));
  }

  async openVote(clue: AdminNerfClueDto): Promise<void> {
    await this.run(async () => {
      const endsAt = this.endsAt ? new Date(this.endsAt) : null;
      this.votes.set(await this.api.openVote(clue.identity!, endsAt, this.announce));
      if (this.reveal()) this.votes.set(await this.api.adminVotes(true));
      this.endsAt = '';
      await this.refreshClues();
    });
  }

  async closeVote(vote: NerfVoteDto): Promise<void> {
    if (!confirm(`Close the vote on "${vote.label}" now and apply its result?`)) return;
    await this.run(async () => {
      this.votes.set(await this.api.closeVote(vote.id!));
      if (this.reveal()) this.votes.set(await this.api.adminVotes(true));
      this.nerfs.set(await this.api.adminNerfs());
      await this.refreshClues();
    });
  }

  async deleteVote(vote: NerfVoteDto): Promise<void> {
    if (!confirm(`Delete the vote on "${vote.label}" with its ballots? A nerf it already set stays.`)) return;
    await this.run(async () => {
      await this.api.deleteVote(vote.id!);
      this.votes.set(await this.api.adminVotes(this.reveal()));
      await this.refreshClues();
    });
  }

  async setNerf(identity: string, percent: number): Promise<void> {
    await this.run(async () => {
      this.nerfs.set(await this.api.setNerf(identity, Math.round(percent)));
      await this.refreshClues();
    });
  }

  async deleteNerf(nerf: AdminNerfDto): Promise<void> {
    await this.run(async () => {
      await this.api.deleteNerf(nerf.id!);
      this.nerfs.set(await this.api.adminNerfs());
      await this.refreshClues();
    });
  }

  private async refreshClues(): Promise<void> {
    if (this.searched()) this.clues.set(await this.api.adminNerfClues(this.query));
  }

  private async run(work: () => Promise<void>): Promise<void> {
    this.busy.set(true);
    this.problem.set(null);
    try {
      await work();
    } catch (e) {
      this.problem.set(errorMessage(e));
    } finally {
      this.busy.set(false);
    }
  }
}
