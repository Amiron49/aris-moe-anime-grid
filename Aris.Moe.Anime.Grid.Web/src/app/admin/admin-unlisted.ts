import { ChangeDetectionStrategy, Component, OnInit, PendingTasks, inject, signal } from '@angular/core';
import { DatePipe } from '@angular/common';
import { RouterLink } from '@angular/router';
import { AdminGridDraftDto, AdminUnlistedGridDto } from '../api/models';
import { ApiService, errorMessage } from '../core/api.service';
import { copyText, unlistedLink } from '../core/share';
import { Skeleton, SkeletonRegion } from '../shared/skeleton';
import { GridClues, GridDraftEditor } from './grid-draft-editor';

/** Longest name the server takes. */
export const maxNameLength = 100;

/**
 * Special grids: made outside the daily schedule and played by anyone with the link. Their plays never count for
 * stats, streaks or leaderboards. A new one is a draft to look at first; only saving it stores it and gives it a link.
 */
@Component({
  selector: 'app-admin-unlisted',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [DatePipe, GridClues, GridDraftEditor, RouterLink, Skeleton, SkeletonRegion],
  template: `
    <section class="generation">
      <h3>New special grid</h3>
      <p class="note">
        A special grid isn't tied to a day. Anyone with its link can play it, and their plays don't count for stats,
        streaks or the leaderboard. You see a preview first; only saving it stores it and makes its link.
      </p>
      @if (creating()) {
        <app-grid-draft-editor confirmLabel="Save and get link" [working]="busy()" (confirmed)="save($event)"
          (cancelled)="creating.set(false)">
          <label class="name">
            Name
            <input #nameInput class="name-input" type="text" [maxLength]="maxNameLength"
              placeholder="optional, players see it" [value]="name()" (input)="name.set(nameInput.value)"
              [disabled]="busy()" />
          </label>
        </app-grid-draft-editor>
      } @else {
        <button type="button" (click)="startCreating()" [disabled]="busy()">New special grid…</button>
      }
    </section>

    @if (message()) {
      <p class="message" role="status">{{ message() }}</p>
    }
    @if (problem()) {
      <p class="problem" role="alert">{{ problem() }}</p>
    }

    @if (grids(); as grids) {
      @for (g of grids; track g.gridId) {
        <article>
          <header>
            @if (renaming() === g.gridId) {
              <div class="bar">
                <input #renameInput class="name-input" type="text" [maxLength]="maxNameLength" [value]="g.name ?? ''"
                  aria-label="New name" placeholder="no name" (keydown.enter)="rename(g, renameInput.value)" />
                <button type="button" (click)="rename(g, renameInput.value)" [disabled]="busy()">Save name</button>
                <button type="button" (click)="renaming.set(null)">Cancel</button>
              </div>
            } @else {
              <h3>
                {{ g.name || 'Special grid' }}
                <button type="button" class="small" (click)="renaming.set(g.gridId ?? null)" [disabled]="busy()">Rename</button>
                <span class="created note">made {{ g.createdAt | date: 'medium' }}</span>
              </h3>
            }
            <span class="note">
              {{ g.stats?.players }} played · {{ g.stats?.finished }} finished · {{ g.stats?.gaveUp }} gave up
              @if (g.stats?.averageScore != null) { · avg score {{ g.stats?.averageScore }} }
              @if (g.difficulty != null) { · difficulty {{ g.difficulty }}/100 }
            </span>
          </header>
          <div class="bar link">
            <input class="url" type="text" readonly [value]="link(g)" (focus)="$any($event.target).select()"
              [attr.aria-label]="'Link to ' + (g.name || 'this special grid')" />
            <button type="button" (click)="copy(g)">Copy link</button>
            <a [routerLink]="['/g', g.linkId]">Open</a>
          </div>
          <app-grid-clues [grid]="g" />
          @if (confirming() === g.gridId) {
            <p>
              Turn off this link? Nobody can open the grid afterwards.
              @if (g.stats?.players) { Its {{ g.stats?.players }} plays stay in the database. }
            </p>
            <button type="button" class="danger" (click)="remove(g)" [disabled]="busy()">Turn off link</button>
            <button type="button" (click)="confirming.set(null)">Cancel</button>
          } @else {
            <button type="button" (click)="confirming.set(g.gridId ?? null)" [disabled]="busy()">Turn off…</button>
          }
        </article>
      } @empty {
        <p class="note">No special grids yet.</p>
      }
    } @else if (!problem()) {
      <app-skeleton-region label="Loading special grids…">
        <article>
          <header><h3><app-skeleton width="10em" /></h3></header>
          <app-skeleton width="24em" />
        </article>
      </app-skeleton-region>
    }
  `,
  styles: `
    .bar { display: flex; gap: 0.5rem; align-items: center; flex-wrap: wrap; margin-bottom: 0.5rem; }
    button { font: inherit; padding: 0.3rem 0.75rem; border: 1px solid var(--fg); background: var(--bg); cursor: pointer;
      margin-right: 0.35rem; }
    button:disabled { opacity: 0.5; cursor: default; }
    button.danger, button.primary { background: var(--fg); color: var(--bg); }

    .generation { border: 1px solid var(--fg); padding: 0.75rem; margin-bottom: 1rem; }
    .generation label.name { display: flex; gap: 0.5rem; align-items: center; }
    input, select { font: inherit; padding: 0.2rem 0.4rem; }
    .name-input { width: 16em; max-width: 100%; }
    button.small { font-size: 0.8rem; padding: 0.1rem 0.4rem; margin-left: 0.35rem; font-weight: normal; }
    .url { flex: 1 1 18rem; min-width: 0; }
    article { border: 1px solid var(--fg); padding: 0.75rem; margin-bottom: 0.75rem; }
    header { display: flex; justify-content: space-between; flex-wrap: wrap; gap: 0.25rem 1rem; align-items: baseline; }
    h3 { font-size: 1rem; margin: 0 0 0.5rem; }
    .created { font-weight: normal; margin-left: 0.35rem; }
    .note { font-size: 0.85rem; color: var(--muted); }
    .message { border: 1px solid var(--fg); padding: 0.5rem; }
    .problem { border: 2px solid var(--danger); padding: 0.5rem; }
  `,
})
export class AdminUnlisted implements OnInit {
  private readonly api = inject(ApiService);
  private readonly pendingTasks = inject(PendingTasks);

  readonly maxNameLength = maxNameLength;
  /** Null until the list has loaded. */
  readonly grids = signal<AdminUnlistedGridDto[] | null>(null);
  readonly busy = signal(false);
  readonly confirming = signal<string | null>(null);
  /** The grid whose name is being edited. */
  readonly renaming = signal<string | null>(null);
  readonly message = signal<string | null>(null);
  readonly problem = signal<string | null>(null);
  /** Whether the new-grid editor is open. */
  readonly creating = signal(false);
  readonly name = signal('');

  async ngOnInit(): Promise<void> {
    // A pending task, so the app counts as busy (and tests wait) until the first load is done.
    const done = this.pendingTasks.add();
    try {
      await this.load();
    } finally {
      done();
    }
  }

  link(g: AdminUnlistedGridDto): string {
    return unlistedLink(g.linkId ?? '');
  }

  startCreating(): void {
    this.message.set(null);
    this.problem.set(null);
    this.name.set('');
    this.creating.set(true);
  }

  /** Saves the previewed draft: from now on it is stored and has a link. */
  save(draft: AdminGridDraftDto): Promise<void> {
    return this.run(async () => {
      const grid = await this.api.createUnlistedGrid(draft.draftId ?? '', this.name().trim() || null);
      this.creating.set(false);
      this.name.set('');
      const copied = await copyText(this.link(grid));
      this.message.set(
        `Saved ${grid.name ? `“${grid.name}”` : 'the special grid'}.` + (copied ? ' Its link is copied.' : ''),
      );
    });
  }

  async copy(g: AdminUnlistedGridDto): Promise<void> {
    const copied = await copyText(this.link(g));
    this.message.set(copied ? 'Link copied.' : 'Could not copy the link; select it and copy it yourself.');
  }

  rename(g: AdminUnlistedGridDto, name: string): Promise<void> {
    return this.run(async () => {
      const trimmed = name.trim();
      await this.api.renameUnlistedGrid(g.gridId ?? '', trimmed || null);
      this.renaming.set(null);
      this.message.set(trimmed ? `Renamed it to “${trimmed}”.` : 'Removed the name.');
    });
  }

  remove(g: AdminUnlistedGridDto): Promise<void> {
    return this.run(async () => {
      await this.api.deleteUnlistedGrid(g.gridId ?? '');
      this.message.set(`Turned off the link of ${g.name ? `“${g.name}”` : 'the special grid'}.`);
    });
  }

  private async load(): Promise<void> {
    try {
      this.grids.set(await this.api.unlistedGrids());
    } catch (e) {
      this.problem.set(errorMessage(e));
    }
  }

  private async run(action: () => Promise<void>): Promise<void> {
    this.busy.set(true);
    this.message.set(null);
    this.problem.set(null);
    try {
      await action();
      this.confirming.set(null);
      await this.load();
    } catch (e) {
      this.problem.set(errorMessage(e));
    } finally {
      this.busy.set(false);
    }
  }
}
