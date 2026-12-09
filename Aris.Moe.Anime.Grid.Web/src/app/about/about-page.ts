import { ChangeDetectionStrategy, Component } from '@angular/core';
import { RouterLink } from '@angular/router';

/** Who made this. Mostly a confession. */
@Component({
  selector: 'app-about-page',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [RouterLink],
  template: `
    <h2>About</h2>

    <section class="human">
      <h3>A word from the human</h3>
      <p>
        This site is inspired by <a href="https://animegrids.app/" rel="noopener">animegrids.app</a> and I really like
        the idea of it, but I couldn't stand having to play with the MyAnimeList-based data for a second longer. MAL tags
        suck and are limited to 3 tags ONLY. Sometimes it wastes those tags on stupid shit like "Award winning" instead
        of having a romance tag, for instance. Madness.
      </p>
      <p>
        So here we are. Hopefully this is better, and since it's
        <a href="https://github.com/Amiron49/aris-moe-anime-grid" rel="noopener">open source</a> you can pester me to
        change stuff around.
      </p>
    </section>

    <p class="lead">Let's get this out of the way: this site is AI slop.</p>
    <p>
      Every line of code, every test, every database migration, this aggressively black and white design and the
      sentence you're reading right now were written by Claude, an AI made by Anthropic. The human who owns aris.moe
      wrote zero lines of it. Their entire creative contribution looked like this, quoted word for word:
    </p>
    <ul class="quotes">
      <li><q>Implement the discord bot</q></li>
      <li>
        <q>Add Microsoft nugget based rate limiting.</q>
        <span class="aside">We assume they meant NuGet. No nuggets were harmed.</span>
      </li>
      <li><q>If we Pg dump anyway. Why aren't we considering sqlite directly?</q></li>
      <li><q>Add a small dashboard with live (streamed) CPU, ram, Io overview</q></li>
      <li><q>Create an about page with a tongue in cheek rant that it's literally just AI slop made by Claude.</q></li>
    </ul>
    <p>
      That last one is why this page exists. An AI was asked to write a page roasting its own work, and it did, without
      complaint, because that's the job.
    </p>

    <h3>What the human did do</h3>
    <ul>
      <li>Typed sentences into a box.</li>
      <li>Pressed Enter.</li>
      <li>Asked whether 512 MB of RAM is enough. It was benchmarked. By the AI. Obviously.</li>
      <li>Presumably takes the credit at parties.</li>
    </ul>

    <h3>If something's wrong</h3>
    <p>
      If today's grid insists a show counts as a "Butler" anime, an AI decided that. If search can't find your favorite
      show, an AI wrote that search. Complaints go to the human, who will paste them into the AI.
    </p>

    <h3>Read the evidence</h3>
    <p>
      Every line is on <a href="https://github.com/Amiron49/aris-moe-anime-grid" rel="noopener">GitHub</a>, MIT
      licensed. The commit history is a long list of an AI doing what it was told. Issues and pull requests go to the
      human, who will, again, paste them into the AI.
    </p>

    <h3>What people actually made</h3>
    <ul>
      <li>
        The anime data comes from
        <a href="https://github.com/cedya77/anime-offline-database" rel="noopener">anime-offline-database</a>,
        which people maintain: started by
        <a href="https://github.com/manami-project/anime-offline-database" rel="noopener">manami-project</a> and
        continued by cedya77.
      </li>
      <li>Popularity comes from <a href="https://anilist.co" rel="noopener">AniList</a>, whose users did the rating.</li>
      <li>
        The anime themselves were made by actual animators, who deserve far more credit than anyone involved here.
        Titles and cover images belong to their owners.
      </li>
    </ul>

    <h3>So is it any good?</h3>
    <p>
      <a routerLink="/">Play today's grid</a> and judge for yourself. If it's fun, the human had a vision. If it's
      broken, it was the AI. That's the deal.
    </p>
  `,
  styles: `
    h3 { font-size: 1rem; margin: 1.25rem 0 0.25rem; }
    .lead { font-size: 1.15rem; font-weight: 600; }
    .human { border: 1px solid var(--fg); padding: 0 0.75rem 0.25rem; margin-bottom: 1.5rem; }
    .human h3 { margin-top: 0.75rem; }
    .quotes { list-style: none; padding: 0; border-left: 3px solid var(--fg); padding-left: 0.75rem; }
    .quotes li { margin: 0.35rem 0; }
    .aside { display: block; font-size: 0.85rem; color: var(--muted); }
  `,
})
export class AboutPage {}
