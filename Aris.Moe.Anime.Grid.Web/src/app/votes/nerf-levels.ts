import { ChangeDetectionStrategy, Component, input } from '@angular/core';
import { DecimalPipe } from '@angular/common';
import { ClueMatchCountsDto, NerfLevel, NerfLevelObject } from '../api/models';

/** The vote choices, weakest first, with what players read. */
export const NERF_CHOICES: { level: NerfLevel; label: string }[] = [
  { level: NerfLevelObject.ChangeNothing, label: 'Change nothing' },
  { level: NerfLevelObject.Less10, label: '10% less likely' },
  { level: NerfLevelObject.Less25, label: '25% less likely' },
  { level: NerfLevelObject.Less50, label: '50% less likely' },
  { level: NerfLevelObject.Less75, label: '75% less likely' },
  { level: NerfLevelObject.Ban, label: 'Ban it' },
];

export function nerfLabel(level: NerfLevel | null | undefined): string {
  return NERF_CHOICES.find((c) => c.level === level)?.label ?? 'Change nothing';
}

/** How many playable anime match a clue, in all and among the top rated. */
@Component({
  selector: 'app-clue-match-counts',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [DecimalPipe],
  template: `
    @if (counts(); as c) {
      <p class="counts">
        <strong>{{ c.total | number }}</strong> matching anime.
        @for (t of c.tops ?? []; track t.top; let last = $last) {
          <span class="top"><strong>{{ t.matches | number }}</strong> in the top {{ t.top }}{{ last ? ' rated.' : ',' }}</span>
          {{ ' ' }}
        }
      </p>
    }
  `,
  styles: `
    .counts { margin: 0.5rem 0; font-size: 0.85rem; }
    .top { white-space: nowrap; }
  `,
})
export class ClueMatchCounts {
  readonly counts = input<ClueMatchCountsDto | null | undefined>(null);
}
