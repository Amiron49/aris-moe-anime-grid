import { ChangeDetectionStrategy, Component, computed, input, signal } from '@angular/core';

export interface ChartSeries {
  name: string;
  color: string;
  /** One value per time; null where it wasn't measured. */
  values: (number | null)[];
}

const WIDTH = 600;
const HEIGHT = 120;

/**
 * A small line chart over the last few minutes, with a legend showing the latest values and a crosshair that shows
 * the values under the pointer.
 */
@Component({
  selector: 'app-metric-chart',
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <figure>
      <figcaption>
        <span class="title">{{ title() }}</span>
        <span class="legend">
          @for (s of shown(); track s.name) {
            <span class="key"><i [style.background]="s.color"></i>{{ s.name }} {{ format()(at(s, focus())) }}</span>
          }
        </span>
      </figcaption>
      <div class="plot">
        <div class="axis"><span>{{ format()(top()) }}</span><span>0</span></div>
        <div class="area" (pointermove)="move($event)" (pointerleave)="hover.set(null)">
        <svg [attr.viewBox]="'0 0 ' + width + ' ' + height" preserveAspectRatio="none" role="img"
             [attr.aria-label]="title()">
          <line class="grid" x1="0" [attr.x2]="width" y1="0.5" y2="0.5" />
          <line class="grid" x1="0" [attr.x2]="width" [attr.y1]="height / 2" [attr.y2]="height / 2" />
          <line class="base" x1="0" [attr.x2]="width" [attr.y1]="height - 0.5" [attr.y2]="height - 0.5" />
          @for (s of shown(); track s.name) {
            <path [attr.d]="path(s.values)" [attr.stroke]="s.color" />
          }
          @if (hover() !== null) {
            <line class="cross" [attr.x1]="x(hover()!)" [attr.x2]="x(hover()!)" y1="0" [attr.y2]="height" />
          }
        </svg>
        @if (hover() !== null) {
          <div class="tip" [class.left]="hover()! > length() / 2" [style.left.%]="(x(hover()!) / width) * 100">
            <div class="when">{{ ago(hover()!) }}</div>
            @for (s of shown(); track s.name) {
              <div><i [style.background]="s.color"></i>{{ s.name }} <b>{{ format()(s.values[hover()!]) }}</b></div>
            }
          </div>
        }
        </div>
      </div>
    </figure>
  `,
  styles: `
    figure { margin: 0; border: 1px solid var(--fg); padding: 0.5rem 0.6rem; }
    figcaption { display: flex; flex-wrap: wrap; justify-content: space-between; gap: 0.25rem 0.75rem;
      font-size: 0.85rem; margin-bottom: 0.35rem; }
    .title { font-weight: 600; }
    .legend { display: flex; flex-wrap: wrap; gap: 0.15rem 0.75rem; color: var(--fg); font-variant-numeric: tabular-nums; }
    i { display: inline-block; width: 0.75rem; height: 2px; vertical-align: middle; margin-right: 0.3rem; }
    .plot { display: flex; gap: 0.3rem; }
    .axis { display: flex; flex-direction: column; justify-content: space-between; width: 4.2rem; flex: none;
      text-align: right; font-size: 0.7rem; color: var(--muted); font-variant-numeric: tabular-nums; margin: -0.35rem 0; }
    .area { position: relative; flex: 1; min-width: 0; touch-action: none; }
    svg { display: block; width: 100%; height: 7.5rem; overflow: visible; }
    path { fill: none; stroke-width: 2; stroke-linejoin: round; stroke-linecap: round; vector-effect: non-scaling-stroke; }
    .grid { stroke: var(--line); stroke-width: 1; vector-effect: non-scaling-stroke; }
    .base { stroke: var(--faint); stroke-width: 1; vector-effect: non-scaling-stroke; }
    .cross { stroke: var(--fg); stroke-width: 1; stroke-dasharray: 3 3; vector-effect: non-scaling-stroke; }
    .tip { position: absolute; top: 0; transform: translateX(0.6rem);
      background: var(--bg); border: 1px solid var(--fg); padding: 0.3rem 0.45rem; font-size: 0.78rem; white-space: nowrap;
      pointer-events: none; font-variant-numeric: tabular-nums; z-index: 1; }
    .tip.left { transform: translateX(calc(-100% - 0.6rem)); }
    .tip .when { color: var(--muted); margin-bottom: 0.15rem; }
  `,
})
export class MetricChart {
  readonly title = input.required<string>();
  readonly series = input.required<ChartSeries[]>();
  /** Seconds between two values, for the "seconds ago" in the tooltip. */
  readonly interval = input(2);
  /** A fixed top of the scale, such as 100 for percentages; otherwise the largest value, rounded up. */
  readonly max = input<number | null>(null);
  readonly format = input<(value: number | null | undefined) => string>((v) => (v == null ? '–' : String(v)));

  readonly width = WIDTH;
  readonly height = HEIGHT;
  readonly hover = signal<number | null>(null);

  /** Series that have at least one value; the others aren't measured on this server. */
  readonly shown = computed(() => this.series().filter((s) => s.values.some((v) => v != null)));
  readonly length = computed(() => Math.max(0, ...this.series().map((s) => s.values.length)));
  readonly focus = computed(() => this.hover() ?? this.length() - 1);
  readonly top = computed(() => {
    const fixed = this.max();
    if (fixed != null) return fixed;
    const largest = Math.max(0, ...this.shown().flatMap((s) => s.values.filter((v): v is number => v != null)));
    return niceCeiling(largest);
  });

  x(index: number): number {
    const n = this.length();
    return n <= 1 ? WIDTH : (index / (n - 1)) * WIDTH;
  }

  path(values: (number | null)[]): string {
    const top = this.top() || 1;
    let d = '';
    let pen = false;
    values.forEach((v, i) => {
      if (v == null) {
        pen = false;
        return;
      }
      const y = HEIGHT - (Math.min(v, top) / top) * HEIGHT;
      d += `${pen ? 'L' : 'M'}${this.x(i).toFixed(1)},${y.toFixed(1)}`;
      pen = true;
    });
    return d;
  }

  at(s: ChartSeries, index: number): number | null {
    return s.values[index] ?? null;
  }

  ago(index: number): string {
    const seconds = (this.length() - 1 - index) * this.interval();
    return seconds === 0 ? 'now' : `${seconds} s ago`;
  }

  move(event: PointerEvent): void {
    const box = (event.currentTarget as HTMLElement).getBoundingClientRect();
    const n = this.length();
    if (n === 0 || box.width === 0) return;
    const ratio = Math.min(1, Math.max(0, (event.clientX - box.left) / box.width));
    this.hover.set(Math.round(ratio * (n - 1)));
  }
}

/** 1, 2 or 5 times a power of ten, at or above the value, so the top of the scale reads cleanly. */
export function niceCeiling(value: number): number {
  if (value <= 0) return 1;
  const power = 10 ** Math.floor(Math.log10(value));
  for (const step of [1, 2, 5, 10]) if (value <= step * power) return step * power;
  return 10 * power;
}
