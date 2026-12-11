import {
  ChangeDetectionStrategy,
  Component,
  computed,
  effect,
  inject,
  input,
  signal,
  untracked,
  viewChild,
} from '@angular/core';
import { RouterLink } from '@angular/router';
import { AnimeSearchResultDto, GridStateDto, RestrictionDto, RevealDto } from '../api/models';
import { ApiService, GridRef, errorMessage } from '../core/api.service';
import { ClockService, formatCountdown } from '../core/clock';
import { animeOf } from '../core/tiers';
import { PickerComponent } from '../picker/picker';
import { ResultComponent } from '../result/result';
import { CellComponent } from './cell';
import { HowToPlay } from '../help/how-to-play';
import { Skeleton, SkeletonRegion } from '../shared/skeleton';

/** Label widths of the stand-in grid's headers while it loads; one per row and column of a 3×3 grid. */
const skeletonLines = ['80%', '60%', '70%'];

/**
 * The daily puzzle: the grid, the picker and, once finished, the result. Also plays unlisted grids (/g/:id): special
 * grids an admin shares by link and practice grids players make. Neither counts for stats, streaks or leaderboards.
 */
@Component({
  selector: 'app-game-page',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [CellComponent, PickerComponent, ResultComponent, RouterLink, Skeleton, SkeletonRegion],
  templateUrl: './game-page.html',
  styleUrl: './game-page.css',
})
export class GamePage {
  private readonly api = inject(ApiService);
  private readonly clock = inject(ClockService);
  protected readonly howToPlay = inject(HowToPlay);

  /** From the `?date=` query parameter, for archive plays. */
  readonly date = input<string | undefined>(undefined);
  /** From the `/g/:id` route: the ID from an unlisted grid's link. */
  readonly id = input<string | undefined>(undefined);

  /** The grid this page plays. */
  protected readonly ref = computed<GridRef>(() => {
    const id = this.id();
    return id ? { unlisted: id } : { date: this.date() };
  });
  protected readonly isUnlisted = computed(() => !!this.id());
  protected readonly isPractice = computed(() => !!this.grid()?.practiceExpiresAt);
  /** Practice grids let the player change or remove picks until they give up, even once every cell is filled. */
  protected readonly canChangePicks = computed(() => this.isPractice() && !this.grid()?.gaveUp);
  /** The title of the open cell's current pick, when it can be changed. */
  protected readonly pickerCurrent = computed<string | null>(() => {
    const index = this.pickerIndex();
    if (index == null || !this.canChangePicks()) return null;
    return this.grid()?.cells?.find((c) => c.index === index)?.anime?.title ?? null;
  });
  /** How long until a practice grid is deleted, like "5h 03m 10s"; null for any other grid. */
  protected readonly practiceLeft = computed(() => {
    const expires = this.grid()?.practiceExpiresAt;
    return expires ? formatCountdown(expires.getTime() - this.clock.now()) : null;
  });

  protected readonly grid = signal<GridStateDto | null>(null);
  protected readonly loadError = signal<string | null>(null);
  protected readonly pickerIndex = signal<number | null>(null);
  protected readonly pickerError = signal<string | null>(null);
  protected readonly flashIndex = signal<number | null>(null);
  protected readonly busy = signal(false);
  protected readonly confirmingGiveUp = signal(false);
  protected readonly openLabel = signal<string | null>(null);
  protected readonly reveal = signal<RevealDto | null>(null);
  protected readonly revealError = signal<string | null>(null);

  private readonly picker = viewChild(PickerComponent);
  protected readonly skeletonLines = skeletonLines;

  protected readonly size = computed(() => this.grid()?.size ?? 0);
  protected readonly rows = computed(() => {
    const grid = this.grid();
    if (!grid) return [];
    const size = grid.size ?? 0;
    const cells = [...(grid.cells ?? [])].sort((a, b) => (a.index ?? 0) - (b.index ?? 0));
    return (grid.rows ?? []).map((row, r) => ({
      restriction: row,
      cells: cells.slice(r * size, r * size + size),
    }));
  });
  protected readonly filled = computed(
    () => (this.grid()?.cells ?? []).filter((c) => animeOf(c) || c.isPlaceholder).length,
  );
  protected readonly isArchive = computed(() => {
    const grid = this.grid();
    return !!grid && !grid.unlistedId && grid.date?.toString() !== grid.today?.toString();
  });
  protected readonly countdown = computed(() => {
    const next = this.grid()?.nextGridAt;
    return next ? formatCountdown(next.getTime() - this.clock.now()) : '';
  });
  protected readonly pickerColumn = computed<RestrictionDto>(
    () => this.restrictionsFor(this.pickerIndex()).column,
  );
  protected readonly pickerRow = computed<RestrictionDto>(() => this.restrictionsFor(this.pickerIndex()).row);
  /** How many anime fit the open cell, from the server; shown in the picker the whole time. */
  protected readonly pickerPossible = computed<number | null>(() => {
    const index = this.pickerIndex();
    return index == null ? null : (this.grid()?.cells?.find((c) => c.index === index)?.possibleMatches ?? null);
  });

  constructor() {
    effect(() => {
      const ref = this.ref();
      untracked(() => this.load(ref));
    });

    // A new puzzle appears at rollover: reload when the countdown runs out on today's grid.
    effect(() => {
      const grid = this.grid();
      const now = this.clock.now();
      if (grid?.nextGridAt && !this.date() && !this.id() && now >= grid.nextGridAt.getTime() + 2000) {
        untracked(() => {
          if (!this.busy()) void this.load({});
        });
      }
    });
  }

  protected async load(ref: GridRef): Promise<void> {
    this.busy.set(true);
    this.loadError.set(null);
    this.reveal.set(null);
    // Another day (or the next puzzle at rollover): show the stand-in grid instead of the old one until it's here.
    this.closePicker();
    this.grid.set(null);
    try {
      this.setGrid(await this.api.getGrid(ref));
    } catch (e) {
      this.grid.set(null);
      this.loadError.set(errorMessage(e));
    } finally {
      this.busy.set(false);
    }
  }

  protected openPicker(index: number): void {
    if (this.grid()?.isFinished && !this.canChangePicks()) return;
    this.pickerError.set(null);
    this.pickerIndex.set(index);
  }

  protected closePicker(): void {
    this.pickerIndex.set(null);
    this.pickerError.set(null);
  }

  protected async guess(anime: AnimeSearchResultDto): Promise<void> {
    const index = this.pickerIndex();
    if (index === null || this.busy() || anime.id == null) return;
    this.busy.set(true);
    try {
      const response = await this.api.setCell(index, anime.id, this.ref());
      if (response.grid) this.setGrid(response.grid);
      if (response.success) {
        this.closePicker();
      } else {
        this.pickerError.set(response.errorMessage ?? 'That anime does not fit this cell.');
        this.picker()?.clearSelection();
        this.flash(index);
      }
    } catch (e) {
      this.pickerError.set(errorMessage(e));
    } finally {
      this.busy.set(false);
    }
  }

  protected async removePick(): Promise<void> {
    const index = this.pickerIndex();
    const unlisted = this.id();
    if (index === null || !unlisted || this.busy()) return;
    this.busy.set(true);
    try {
      this.reveal.set(null);
      this.setGrid(await this.api.clearCell(index, unlisted));
      this.closePicker();
    } catch (e) {
      this.pickerError.set(errorMessage(e));
    } finally {
      this.busy.set(false);
    }
  }

  protected async giveUp(): Promise<void> {
    this.confirmingGiveUp.set(false);
    this.busy.set(true);
    try {
      this.setGrid(await this.api.giveUp(this.ref()));
    } catch (e) {
      this.loadError.set(errorMessage(e));
    } finally {
      this.busy.set(false);
    }
  }

  protected toggleLabel(key: string): void {
    this.openLabel.update((open) => (open === key ? null : key));
  }

  protected cellLabel(index: number): string {
    const { column, row } = this.restrictionsFor(index);
    return `Pick an anime for ${column.label} and ${row.label}`;
  }

  private setGrid(grid: GridStateDto): void {
    this.grid.set(grid);
    if (grid.isFinished && !this.reveal()) {
      this.closePicker();
      void this.loadReveal();
    }
  }

  private async loadReveal(): Promise<void> {
    this.revealError.set(null);
    try {
      this.reveal.set(await this.api.reveal(this.ref()));
    } catch (e) {
      this.revealError.set(errorMessage(e));
    }
  }

  private flash(index: number): void {
    this.flashIndex.set(index);
    setTimeout(() => this.flashIndex.update((i) => (i === index ? null : i)), 1200);
  }

  private restrictionsFor(index: number | null): { column: RestrictionDto; row: RestrictionDto } {
    const grid = this.grid();
    const size = grid?.size ?? 1;
    const i = index ?? 0;
    return {
      column: grid?.columns?.[i % size] ?? {},
      row: grid?.rows?.[Math.floor(i / size)] ?? {},
    };
  }
}
