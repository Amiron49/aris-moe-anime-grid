import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { DatePipe, DecimalPipe, PercentPipe } from '@angular/common';
import { FormsModule } from '@angular/forms';
import { AdminAnimeDto, AdminAnimeSearchResultDto } from '../api/models';
import { ApiService, errorMessage } from '../core/api.service';
import { Loading, Skeleton, SkeletonRegion } from '../shared/skeleton';

/** Readable names for the server's title trait flags. */
const traitLabels: Record<string, string> = {
  HasNumber: 'Has a number',
  OneWord: 'One word',
  Honorific: 'Has an honorific',
};

/**
 * Look up any anime, playable or not, and see everything the game knows about it: the anime database's data, whether
 * it can be an answer, its popularity and rarity score, and which clues it satisfies.
 */
@Component({
  selector: 'app-admin-anime',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [DatePipe, DecimalPipe, PercentPipe, FormsModule, Loading, Skeleton, SkeletonRegion],
  template: `
    <form class="bar" (ngSubmit)="search()">
      <label for="anime-search" class="visually-hidden">Title, ID or link</label>
      <input
        id="anime-search"
        name="q"
        [(ngModel)]="query"
        placeholder="Title, synonym, ID or MAL/AniList link" />
      <button type="submit" [disabled]="searching() || !query.trim()">Search</button>
    </form>
    <p class="note">Searches every anime in the database, including ones that can't be part of a grid.</p>
    @if (problem()) {
      <p class="problem" role="alert">{{ problem() }}</p>
    }

    @if (results(); as list) {
      <ul class="results" [appLoading]="searching()">
        @for (r of list; track r.id) {
          <li>
            <button type="button" class="hit" [class.selected]="anime()?.id === r.id" (click)="open(r.id!)">
              @if (r.imageUrl) {
                <img [src]="r.imageUrl" alt="" loading="lazy" referrerpolicy="no-referrer" />
              }
              <span>
                <strong>{{ r.title }}</strong>
                <span class="meta">{{ r.format }}{{ r.year ? ', ' + r.year : '' }} · #{{ r.id }}</span>
                @if (!r.playable) { <span class="tag">not playable</span> }
              </span>
            </button>
          </li>
        } @empty {
          <li class="note">Nothing matches.</li>
        }
      </ul>
    }

    @if (anime(); as a) {
      <article class="detail" [appLoading]="opening()">
        <header>
          @if (a.imageUrl) {
            <img [src]="a.imageUrl" alt="" referrerpolicy="no-referrer" />
          }
          <div>
            <h3>{{ a.title }}</h3>
            <p class="meta">
              ID {{ a.id }}
              @if (a.malId) { · <a [href]="'https://myanimelist.net/anime/' + a.malId" target="_blank" rel="noopener">MAL {{ a.malId }}</a> }
              @if (a.aniListId) { · <a [href]="'https://anilist.co/anime/' + a.aniListId" target="_blank" rel="noopener">AniList {{ a.aniListId }}</a> }
            </p>
            @if (a.playable) {
              <p class="status ok">Playable: can be part of a grid and an answer.</p>
            } @else {
              <p class="status bad">Not playable. {{ a.notPlayableReason }}</p>
            }
          </div>
        </header>

        <section>
          <h4>Data</h4>
          <dl>
            <dt>Synonyms</dt>
            <dd>{{ a.synonyms?.length ? a.synonyms!.join(' · ') : 'None' }}</dd>
            <dt>Format</dt>
            <dd>{{ a.format }}</dd>
            <dt>Episodes</dt>
            <dd>{{ a.episodes || 'Unknown' }}</dd>
            <dt>Aired</dt>
            <dd>{{ a.season === 'Unknown' ? '' : a.season + ' ' }}{{ a.year || 'Unknown year' }}</dd>
            <dt>Status</dt>
            <dd>{{ a.status }}</dd>
            <dt>Score</dt>
            <dd>{{ a.score != null ? (a.score | number: '1.2-2') : 'None' }}</dd>
            <dt>Rating rank</dt>
            <dd>{{ a.ratingRank ? '#' + a.ratingRank + ' among playable anime' : 'Not ranked' }}</dd>
            <dt>Listed on</dt>
            <dd>{{ a.sourceCount }} anime {{ a.sourceCount === 1 ? 'database' : 'databases' }}</dd>
          </dl>
        </section>

        <section>
          <h4>Popularity and rarity</h4>
          <dl>
            <dt>AniList popularity</dt>
            <dd>
              @if (!a.popularity?.loaded) {
                No popularity list loaded
              } @else if (a.popularity?.rank) {
                #{{ a.popularity!.rank }} of {{ a.popularity!.listSize }}
              } @else {
                Outside the top {{ a.popularity!.listSize }}
              }
              @if (a.popularity?.users != null) { ({{ a.popularity!.users | number }} users) }
              @if (a.popularity?.fetchedAt) {
                <span class="meta">, list from {{ a.popularity!.fetchedAt | date: 'mediumDate' }}</span>
              }
            </dd>
            <dt>Cell score</dt>
            <dd>
              <strong>{{ a.rarity?.cellScore }}</strong> ({{ tierLabel(a.rarity?.tier) }}), obscurity
              {{ a.rarity?.obscurity | percent: '1.0-1' }} from {{ a.rarity?.source }}
            </dd>
            <dt>Local estimate</dt>
            <dd>{{ a.rarity?.localEstimate | percent: '1.0-1' }} <span class="meta">(used when AniList can't help)</span></dd>
          </dl>
        </section>

        <section>
          <h4>Title</h4>
          <dl>
            <dt>Traits</dt>
            <dd>{{ traits(a) }}</dd>
            <dt>First letter</dt>
            <dd>{{ a.titleFirstLetter ?? 'None (starts with something else)' }}</dd>
          </dl>
        </section>

        <section>
          <h4>Tags, studios and producers</h4>
          <p class="note">Faded ones can't be a clue; hover for why.</p>
          @for (group of [{ name: 'Tags', values: a.tags }, { name: 'Studios', values: a.studios }, { name: 'Producers', values: a.producers }]; track group.name) {
            <p class="chips">
              <span class="label">{{ group.name }}</span>
              @for (v of group.values ?? []; track v.name) {
                <span class="chip" [class.off]="!v.isClue" [title]="v.note ?? 'Can be a clue'">{{ v.name }}</span>
              } @empty {
                <span class="meta">None</span>
              }
            </p>
          }
        </section>

        <section>
          <h4>Clues it satisfies ({{ a.clues?.length ?? 0 }})</h4>
          <p class="note">Clues the generator can build today that this anime would answer. Weight 0 means the type is turned off.</p>
          <div class="scroll">
            <table>
              <thead>
                <tr>
                  <th scope="col">Clue</th>
                  <th scope="col">Type</th>
                  <th scope="col" class="num">Weight</th>
                  <th scope="col" class="num">Playable matches</th>
                </tr>
              </thead>
              <tbody>
                @for (c of a.clues ?? []; track c.identity) {
                  <tr [class.off]="!c.typeWeight">
                    <td [title]="c.description">{{ c.label }}</td>
                    <td>{{ c.type }}</td>
                    <td class="num">{{ c.typeWeight }}</td>
                    <td class="num">{{ c.playableMatches | number }}</td>
                  </tr>
                } @empty {
                  <tr><td colspan="4">None.</td></tr>
                }
              </tbody>
            </table>
          </div>
        </section>

        <section>
          <h4>Related anime ({{ a.relations?.length ?? 0 }})</h4>
          @if (a.relations?.length) {
            <ul class="related">
              @for (r of a.relations; track r.id) {
                <li>
                  <button type="button" class="link" (click)="open(r.id!)">{{ r.title }}</button>
                  <span class="meta">{{ r.format }}{{ r.year ? ', ' + r.year : '' }}</span>
                  @if (!r.playable) { <span class="tag">not playable</span> }
                </li>
              }
            </ul>
          } @else {
            <p class="meta">None.</p>
          }
        </section>
      </article>
    } @else if (opening()) {
      <app-skeleton-region label="Loading anime…">
        <app-skeleton shape="block" height="10rem" />
        <p><app-skeleton width="60%" /></p>
        <p><app-skeleton width="40%" /></p>
      </app-skeleton-region>
    }
  `,
  styles: `
    .bar { display: flex; gap: 0.5rem; align-items: center; flex-wrap: wrap; margin: 0.5rem 0; }
    input { font: inherit; padding: 0.3rem 0.5rem; border: 1px solid var(--fg); background: var(--bg); min-width: 18rem; }
    button { font: inherit; padding: 0.25rem 0.6rem; border: 1px solid var(--fg); background: var(--bg); cursor: pointer; color: inherit; }
    button:disabled { opacity: 0.5; cursor: default; }
    .results { list-style: none; padding: 0; margin: 0.5rem 0 1rem; display: grid; gap: 0.25rem;
      grid-template-columns: repeat(auto-fill, minmax(16rem, 1fr)); max-height: 22rem; overflow-y: auto; }
    .hit { display: flex; gap: 0.5rem; align-items: center; width: 100%; text-align: left; border-color: var(--line); }
    .hit.selected { border-color: var(--fg); border-width: 2px; }
    .hit img { width: 2.5rem; height: 3.5rem; object-fit: cover; flex: none; }
    .hit strong { display: block; }
    .detail header { display: flex; gap: 1rem; align-items: flex-start; flex-wrap: wrap; }
    .detail header img { width: 8rem; max-width: 30vw; }
    h3 { margin: 0 0 0.25rem; }
    h4 { margin: 1.25rem 0 0.5rem; border-bottom: 1px solid var(--line); }
    dl { display: grid; grid-template-columns: max-content 1fr; gap: 0.25rem 1rem; margin: 0; }
    dt { font-weight: 600; }
    dd { margin: 0; }
    .status { padding: 0.25rem 0.5rem; display: inline-block; }
    .status.ok { border: 1px solid var(--fg); }
    .status.bad { border: 2px solid var(--danger); }
    .chips { display: flex; flex-wrap: wrap; gap: 0.3rem; align-items: center; margin: 0.35rem 0; }
    .chips .label { font-weight: 600; min-width: 5.5rem; }
    .chip { border: 1px solid var(--fg); padding: 0 0.4rem; font-size: 0.85rem; }
    .chip.off, tr.off { opacity: 0.45; }
    .chip.off { border-style: dashed; }
    .scroll { overflow-x: auto; }
    table { border-collapse: collapse; width: 100%; font-size: 0.9rem; }
    th, td { border-bottom: 1px solid var(--line); padding: 0.3rem 0.5rem; text-align: left; }
    .num { text-align: right; white-space: nowrap; }
    .related { padding-left: 1.2rem; }
    .link { border: none; padding: 0; text-decoration: underline; background: none; }
    .tag { font-size: 0.75rem; border: 1px solid var(--danger); padding: 0 0.3rem; margin-left: 0.35rem; }
    .meta, .note { font-size: 0.85rem; color: var(--muted); }
    .problem { border: 2px solid var(--danger); padding: 0.5rem; }
    .visually-hidden { position: absolute; width: 1px; height: 1px; overflow: hidden; clip: rect(0 0 0 0); }
  `,
})
export class AdminAnime {
  private readonly api = inject(ApiService);

  query = '';
  readonly results = signal<AdminAnimeSearchResultDto[] | null>(null);
  readonly anime = signal<AdminAnimeDto | null>(null);
  readonly searching = signal(false);
  readonly opening = signal(false);
  readonly problem = signal<string | null>(null);

  async search(): Promise<void> {
    const q = this.query.trim();
    if (!q) return;
    this.searching.set(true);
    this.problem.set(null);
    try {
      const results = await this.api.adminAnimeSearch(q);
      this.results.set(results);
      // One hit (an ID or a link) opens straight away.
      if (results.length === 1) await this.open(results[0].id!);
    } catch (e) {
      this.problem.set(errorMessage(e));
    } finally {
      this.searching.set(false);
    }
  }

  async open(id: number): Promise<void> {
    this.opening.set(true);
    this.problem.set(null);
    try {
      this.anime.set(await this.api.adminAnime(id));
    } catch (e) {
      this.problem.set(errorMessage(e));
    } finally {
      this.opening.set(false);
    }
  }

  traits(a: AdminAnimeDto): string {
    const traits = (a.titleTraits ?? []).map((t) => traitLabels[t] ?? t);
    return traits.length ? traits.join(', ') : 'None';
  }

  tierLabel(tier: string | null | undefined): string {
    return tier === 'VeryRare' ? 'very rare' : (tier ?? '').toLowerCase();
  }
}
