import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { ArchiveDto, ArchiveEntryDto } from '../api/models';
import { ApiService, errorMessage } from '../core/api.service';
import { Skeleton, SkeletonRegion } from '../shared/skeleton';

@Component({
  selector: 'app-archive-page',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [RouterLink, Skeleton, SkeletonRegion],
  template: `
    <h2>Archive</h2>
    <p class="note">Play any past puzzle. Archive plays count toward your stats and streaks.</p>
    @if (archive(); as archive) {
      <ul class="days">
        @for (entry of archive.entries; track entry.date?.toString()) {
          <li>
            <a [routerLink]="['/']" [queryParams]="isToday(entry) ? {} : { date: entry.date?.toString() }">
              <span class="date">{{ entry.date?.toString() }}{{ isToday(entry) ? ' (today)' : '' }}</span>
              <span class="status">{{ status(entry) }}</span>
            </a>
          </li>
        } @empty {
          <li class="empty">No puzzles yet.</li>
        }
      </ul>
    } @else if (error()) {
      <p role="alert">{{ error() }}</p>
    } @else {
      <app-skeleton-region label="Loading the archive…">
        <ul class="days">
          @for (width of dummyStatus; track $index) {
            <li>
              <a>
                <span class="date"><app-skeleton width="6em" /></span>
                <span class="status"><app-skeleton [width]="width" /></span>
              </a>
            </li>
          }
        </ul>
      </app-skeleton-region>
    }
  `,
  styles: `
    .note { font-size: 0.85rem; color: var(--muted); }
    .days { list-style: none; padding: 0; margin: 0; border-top: 1px solid var(--fg); }
    .days li { border-bottom: 1px solid var(--fg); }
    .days a {
      display: flex; justify-content: space-between; gap: 1rem; align-items: center;
      min-height: 2.75rem; padding: 0 0.5rem; text-decoration: none;
    }
    .days a:hover { background: var(--surface); }
    .date { font-weight: 600; }
    .empty { padding: 0.5rem; }
  `,
})
export class ArchivePage {
  private readonly api = inject(ApiService);

  protected readonly archive = signal<ArchiveDto | null>(null);
  protected readonly error = signal<string | null>(null);
  /** Status widths of the stand-in rows while the list loads. */
  protected readonly dummyStatus = ['5em', '7em', '4.5em', '7em', '6em', '5em', '4.5em', '7em'];

  constructor() {
    this.api.archive().then(
      (a) => this.archive.set(a),
      (e) => this.error.set(errorMessage(e)),
    );
  }

  protected isToday(entry: ArchiveEntryDto): boolean {
    return entry.date?.toString() === this.archive()?.to?.toString();
  }

  protected status(entry: ArchiveEntryDto): string {
    switch (entry.status) {
      case 'Finished':
        return `${entry.score} / ${entry.maxScore}${entry.gaveUp ? ' (gave up)' : ''}`;
      case 'InProgress':
        return `In progress · ${entry.score} so far`;
      default:
        return 'Not played';
    }
  }
}
