import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { DatePipe } from '@angular/common';
import { Router, RouterLink } from '@angular/router';
import { PracticeGridDto, PracticeOverviewDto } from '../api/models';
import { ApiService, errorMessage } from '../core/api.service';
import { ClockService, formatCountdown } from '../core/clock';
import { Skeleton, SkeletonRegion } from '../shared/skeleton';

/**
 * Practice grids: the player makes their own grids and plays them like special grids (/g/:id). They never count for
 * stats, streaks or leaderboards, and the server deletes each one, with its plays, a day after it was made.
 */
@Component({
  selector: 'app-practice-page',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [DatePipe, RouterLink, Skeleton, SkeletonRegion],
  template: `
    <h2>Practice</h2>
    <p>
      Make a grid of your own to practise on, as many times as you like. Practice grids don't count for your stats,
      streaks or the leaderboard, and each one is deleted {{ lifetime() }} after you make it.
    </p>

    @if (overview(); as o) {
      <div class="actions">
        <button type="button" (click)="create()" [disabled]="creating() || atLimit() || !o.enabled">
          {{ creating() ? 'Making a grid…' : 'New practice grid' }}
        </button>
        @if (!o.enabled) {
          <span class="note">Practice grids are turned off right now.</span>
        } @else if (atLimit()) {
          <span class="note">That's {{ o.maxGrids }}, the most you can have at once. The oldest is deleted soon.</span>
        }
      </div>
      @if (error()) {
        <p role="alert">{{ error() }}</p>
      }

      @if (o.grids?.length) {
        <h3>Your practice grids</h3>
        <ul class="grids">
          @for (grid of o.grids; track grid.linkId) {
            <li>
              <a [routerLink]="['/g', grid.linkId]">{{ action(grid) }}</a>
              <span>Made {{ grid.createdAt | date: 'shortTime' }}</span>
              <span>{{ grid.filled }}/{{ grid.slots }} filled</span>
              @if (grid.filled || grid.isFinished) {
                <span>{{ grid.score }} points</span>
              }
              <span class="note">Deleted in {{ left(grid) }}</span>
            </li>
          }
        </ul>
      }
    } @else if (loadError()) {
      <p role="alert">{{ loadError() }}</p>
      <button type="button" (click)="load()">Try again</button>
    } @else {
      <app-skeleton-region label="Loading your practice grids…">
        <div class="actions"><button type="button" disabled>New practice grid</button></div>
        <ul class="grids">
          <li><app-skeleton width="16em" /></li>
        </ul>
      </app-skeleton-region>
    }
  `,
  styles: `
    .actions { display: flex; flex-wrap: wrap; align-items: center; gap: 0.75rem; margin: 1rem 0; }
    .grids { list-style: none; padding: 0; margin: 0; }
    .grids li { display: flex; flex-wrap: wrap; gap: 0.4rem 1rem; padding: 0.5rem 0; border-bottom: 1px solid var(--fg); }
    .grids a { font-weight: 600; min-width: 6.5rem; }
    .note { font-size: 0.85rem; color: var(--muted); }
  `,
})
export class PracticePage {
  private readonly api = inject(ApiService);
  private readonly router = inject(Router);
  private readonly clock = inject(ClockService);

  protected readonly overview = signal<PracticeOverviewDto | null>(null);
  protected readonly loadError = signal<string | null>(null);
  protected readonly error = signal<string | null>(null);
  protected readonly creating = signal(false);

  protected readonly atLimit = computed(() => {
    const o = this.overview();
    return !!o?.maxGrids && (o.grids?.length ?? 0) >= o.maxGrids;
  });
  protected readonly lifetime = computed(() => `${this.overview()?.lifetimeHours ?? 24} hours`);

  constructor() {
    void this.load();
  }

  protected async load(): Promise<void> {
    this.loadError.set(null);
    try {
      this.overview.set(await this.api.practiceGrids());
    } catch (e) {
      this.loadError.set(errorMessage(e));
    }
  }

  protected async create(): Promise<void> {
    this.creating.set(true);
    this.error.set(null);
    try {
      const grid = await this.api.createPracticeGrid();
      await this.router.navigate(['/g', grid.linkId]);
    } catch (e) {
      this.error.set(errorMessage(e));
      void this.load();
    } finally {
      this.creating.set(false);
    }
  }

  protected action(grid: PracticeGridDto): string {
    if (grid.isFinished) return 'See result';
    return grid.filled ? 'Continue' : 'Play';
  }

  protected left(grid: PracticeGridDto): string {
    const expires = grid.expiresAt?.getTime() ?? 0;
    return formatCountdown(expires - this.clock.now());
  }
}
