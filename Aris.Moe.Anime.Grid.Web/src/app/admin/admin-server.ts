import { ChangeDetectionStrategy, Component, InjectionToken, OnDestroy, OnInit, computed, inject, signal } from '@angular/core';
import { Skeleton, SkeletonRegion } from '../shared/skeleton';
import { ChartSeries, MetricChart } from './metric-chart';

/** One reading of the server, as /admin/metrics/stream sends it. Linux-only numbers are null elsewhere. */
export interface ServerSample {
  time: string;
  cores: number;
  uptimeSeconds: number;
  processCpu: number | null;
  processMemory: number;
  gcHeap: number;
  threadPoolThreads: number;
  containerCpu: number | null;
  cpuLimitCores: number | null;
  containerMemory: number | null;
  containerMemoryLimit: number | null;
  hostCpu: number | null;
  hostMemoryUsed: number | null;
  hostMemoryTotal: number | null;
  processReadBytesPerSecond: number | null;
  processWriteBytesPerSecond: number | null;
  containerReadBytesPerSecond: number | null;
  containerWriteBytesPerSecond: number | null;
  diskFree: number | null;
  diskTotal: number | null;
  databaseBytes: number | null;
  walBytes: number | null;
}

/** The part of EventSource the dashboard uses, so tests can feed it samples. */
export interface MetricsSource {
  addEventListener(type: string, listener: (event: MessageEvent<string>) => void): void;
  onopen: ((event: Event) => void) | null;
  onerror: ((event: Event) => void) | null;
  readonly readyState: number;
  close(): void;
}

export const METRICS_SOURCE = new InjectionToken<() => MetricsSource>('METRICS_SOURCE', {
  providedIn: 'root',
  factory: () => () => new EventSource(`${globalThis.location?.origin ?? ''}/admin/metrics/stream`) as MetricsSource,
});

const KEEP = 150;
const CLOSED = 2;

// The first three categorical slots, in order: the process, its container, the host.
const PROCESS = '#257de0';
const CONTAINER = '#f47230';
const HOST = '#00b894';

/** Bytes in decimal units (kB, MB, GB), like disk makers and Docker. */
export function bytes(value: number | null | undefined): string {
  if (value == null) return '–';
  const units = ['B', 'kB', 'MB', 'GB', 'TB'];
  let v = value;
  let unit = 0;
  while (v >= 1000 && unit < units.length - 1) {
    v /= 1000;
    unit++;
  }
  return `${v >= 100 || unit === 0 ? Math.round(v) : v.toFixed(1)} ${units[unit]}`;
}

export const rate = (value: number | null | undefined) => (value == null ? '–' : `${bytes(value)}/s`);
export const percent = (value: number | null | undefined) => (value == null ? '–' : `${value.toFixed(1)} %`);

export function duration(seconds: number): string {
  const d = Math.floor(seconds / 86_400);
  const h = Math.floor((seconds % 86_400) / 3600);
  const m = Math.floor((seconds % 3600) / 60);
  if (d > 0) return `${d} d ${h} h`;
  if (h > 0) return `${h} h ${m} min`;
  return `${m} min ${Math.floor(seconds % 60)} s`;
}

/** Live CPU, memory and IO of the server, streamed every couple of seconds. */
@Component({
  selector: 'app-admin-server',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [MetricChart, Skeleton, SkeletonRegion],
  template: `
    <p class="status" [class.down]="state() !== 'live'" role="status">
      @switch (state()) {
        @case ('connecting') { Connecting… }
        @case ('live') { <span class="dot"></span> Live, a new sample every {{ interval() }} seconds. }
        @case ('reconnecting') { Connection lost, trying again… }
        @case ('closed') { The server stopped the stream. Reload the page to try again. }
      }
    </p>

    @if (latest(); as s) {
      <dl class="tiles">
        <div><dt>CPU, this app</dt><dd>{{ percent(s.processCpu) }}</dd><dd class="sub">of {{ s.cores }} cores</dd></div>
        @if (s.containerCpu != null) {
          <div>
            <dt>CPU, container</dt><dd>{{ percent(s.containerCpu) }}</dd>
            <dd class="sub">{{ s.cpuLimitCores != null ? 'of a ' + s.cpuLimitCores + ' core limit' : 'no limit' }}</dd>
          </div>
        }
        @if (s.hostCpu != null) {
          <div><dt>CPU, host</dt><dd>{{ percent(s.hostCpu) }}</dd><dd class="sub">all cores</dd></div>
        }
        <div><dt>Memory, this app</dt><dd>{{ bytes(s.processMemory) }}</dd><dd class="sub">{{ bytes(s.gcHeap) }} managed heap</dd></div>
        @if (s.containerMemory != null) {
          <div>
            <dt>Memory, container</dt><dd>{{ bytes(s.containerMemory) }}</dd>
            <dd class="sub">{{ s.containerMemoryLimit != null ? 'of ' + bytes(s.containerMemoryLimit) : 'no limit' }}</dd>
          </div>
        }
        @if (s.hostMemoryUsed != null) {
          <div><dt>Memory, host</dt><dd>{{ bytes(s.hostMemoryUsed) }}</dd><dd class="sub">of {{ bytes(s.hostMemoryTotal) }}</dd></div>
        }
        @if (s.processWriteBytesPerSecond != null) {
          <div>
            <dt>Disk IO, this app</dt><dd>{{ rate(s.processWriteBytesPerSecond) }}</dd>
            <dd class="sub">written, {{ rate(s.processReadBytesPerSecond) }} read</dd>
          </div>
        }
        <div [class.warn]="lowDisk()">
          <dt>Data volume</dt><dd>{{ bytes(s.diskFree) }}</dd><dd class="sub">free of {{ bytes(s.diskTotal) }}</dd>
        </div>
        @if (s.databaseBytes != null) {
          <div><dt>Database</dt><dd>{{ bytes(s.databaseBytes) }}</dd><dd class="sub">{{ bytes(s.walBytes ?? 0) }} in the WAL</dd></div>
        }
        <div><dt>Uptime</dt><dd>{{ duration(s.uptimeSeconds) }}</dd><dd class="sub">{{ s.threadPoolThreads }} pool threads</dd></div>
      </dl>

      <div class="charts">
        <app-metric-chart title="CPU" [series]="cpu()" [max]="100" [format]="percent" [interval]="interval()" />
        <app-metric-chart title="Memory" [series]="memory()" [format]="bytes" [interval]="interval()" />
        @if (measured(writes())) {
          <app-metric-chart title="Disk writes" [series]="writes()" [format]="rate" [interval]="interval()" />
          <app-metric-chart title="Disk reads" [series]="reads()" [format]="rate" [interval]="interval()" />
        }
      </div>
      <p class="note">
        "This app" is the server process; "container" is everything in its container, Litestream included. Container,
        host and IO numbers come from Linux and are left out where the server can't read them. The last
        {{ samples().length }} samples are shown; hover a chart for older values.
      </p>
    } @else if (state() !== 'connecting') {
      <p>No samples yet.</p>
    } @else {
      <app-skeleton-region label="Waiting for the first sample…">
        <dl class="tiles">
          @for (name of ['CPU, this app', 'Memory, this app', 'Data volume', 'Uptime']; track name) {
            <div>
              <dt>{{ name }}</dt>
              <dd><app-skeleton width="4em" height="1em" /></dd>
              <dd class="sub"><app-skeleton width="6em" /></dd>
            </div>
          }
        </dl>
        <div class="charts">
          @for (name of ['CPU', 'Memory']; track name) {
            <app-skeleton shape="block" height="10rem" />
          }
        </div>
      </app-skeleton-region>
    }
  `,
  styles: `
    .status { font-size: 0.85rem; margin: 0 0 0.75rem; }
    .status.down { border: 2px solid var(--danger); padding: 0.35rem 0.5rem; }
    .dot { display: inline-block; width: 0.55rem; height: 0.55rem; border-radius: 50%; background: var(--fg);
      margin-right: 0.2rem; animation: pulse 2s infinite; }
    @keyframes pulse { 50% { opacity: 0.25; } }
    @media (prefers-reduced-motion: reduce) { .dot { animation: none; } }
    .tiles { display: grid; grid-template-columns: repeat(auto-fill, minmax(10rem, 1fr)); gap: 0.5rem; margin: 0 0 1rem; }
    .tiles div { border: 1px solid var(--fg); padding: 0.5rem 0.6rem; }
    .tiles div.warn { border: 2px solid var(--danger); }
    dt { font-size: 0.8rem; color: var(--muted); }
    dd { margin: 0.15rem 0 0; font-size: 1.35rem; font-weight: 600; font-variant-numeric: tabular-nums; }
    dd.sub { font-size: 0.78rem; font-weight: 400; color: var(--muted); }
    .charts { display: grid; grid-template-columns: repeat(auto-fit, minmax(20rem, 1fr)); gap: 0.75rem; }
    .note { font-size: 0.85rem; color: var(--muted); }
  `,
})
export class AdminServer implements OnInit, OnDestroy {
  private readonly open = inject(METRICS_SOURCE);
  private source: MetricsSource | null = null;

  readonly samples = signal<ServerSample[]>([]);
  readonly state = signal<'connecting' | 'live' | 'reconnecting' | 'closed'>('connecting');
  readonly latest = computed(() => this.samples().at(-1) ?? null);
  readonly interval = computed(() => {
    const s = this.samples();
    if (s.length < 2) return 2;
    return Math.max(1, Math.round((Date.parse(s.at(-1)!.time) - Date.parse(s.at(-2)!.time)) / 1000));
  });
  readonly lowDisk = computed(() => {
    const s = this.latest();
    return s?.diskFree != null && s.diskTotal ? s.diskFree / s.diskTotal < 0.1 : false;
  });

  readonly cpu = computed(() => this.chart('processCpu', 'containerCpu', 'hostCpu'));
  readonly memory = computed(() => this.chart('processMemory', 'containerMemory', 'hostMemoryUsed'));
  readonly writes = computed(() => this.chart('processWriteBytesPerSecond', 'containerWriteBytesPerSecond'));
  readonly reads = computed(() => this.chart('processReadBytesPerSecond', 'containerReadBytesPerSecond'));

  readonly bytes = bytes;
  readonly rate = rate;
  readonly percent = percent;
  readonly duration = duration;

  /** Whether any line of the chart has a value; disk IO, for one, is only measured on Linux. */
  measured(series: ChartSeries[]): boolean {
    return series.some((s) => s.values.some((v) => v != null));
  }

  ngOnInit(): void {
    const source = (this.source = this.open());
    source.addEventListener('history', (e) => this.samples.set((JSON.parse(e.data) as ServerSample[]).slice(-KEEP)));
    source.addEventListener('sample', (e) => {
      const sample = JSON.parse(e.data) as ServerSample;
      this.samples.update((list) => [...list, sample].slice(-KEEP));
      this.state.set('live');
    });
    source.onopen = () => this.state.set('live');
    // EventSource tries again by itself, unless the server refused (not an admin any more), which closes it.
    source.onerror = () => this.state.set(source.readyState === CLOSED ? 'closed' : 'reconnecting');
  }

  ngOnDestroy(): void {
    this.source?.close();
  }

  private chart(process: keyof ServerSample, container: keyof ServerSample, host?: keyof ServerSample): ChartSeries[] {
    const values = (key: keyof ServerSample) => this.samples().map((s) => s[key] as number | null);
    const series: ChartSeries[] = [
      { name: 'This app', color: PROCESS, values: values(process) },
      { name: 'Container', color: CONTAINER, values: values(container) },
    ];
    if (host) series.push({ name: 'Host', color: HOST, values: values(host) });
    return series;
  }
}
