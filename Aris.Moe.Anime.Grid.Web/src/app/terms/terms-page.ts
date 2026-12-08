import { ChangeDetectionStrategy, Component } from '@angular/core';
import { RouterLink } from '@angular/router';

/** Terms of service for the site and the Discord bot. Short, because the service is a free hobby project. */
@Component({
  selector: 'app-terms-page',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [RouterLink],
  template: `
    <h2>Terms of service</h2>
    <p class="lead">
      Anime Grid is a free, non-commercial hobby project run by one person (see the <a routerLink="/imprint">Impressum</a>).
      These terms cover the website anime-grid.aris.moe and the Anime Grid Discord bot. By using either, you agree to them.
    </p>

    <h3>The service</h3>
    <p>
      You get a daily anime puzzle, your stats, and optionally an account and the Discord bot. It costs nothing and comes
      with no promises: features can change or go away, the site can be down, and anime data, scores or rarity can be wrong.
      There is no right to any particular feature or to the service continuing to exist.
    </p>

    <h3>Fair use</h3>
    <ul>
      <li>Play yourself. Don't use bots, scripts or scrapers against the site or its API, and don't try to get around rate limits.</li>
      <li>Don't attack, overload or probe the service, and don't try to reach other people's data.</li>
      <li>Display names must not be offensive, impersonate someone or advertise anything.</li>
      <li>Don't use the service for anything illegal.</li>
    </ul>

    <h3>Discord bot</h3>
    <p>
      The bot only does what its commands are used for: it posts daily announcements where a server's managers turned them
      on, and players' results where they turned autopost on or ran <code>/animegrid result</code>. Server managers decide
      which channel it posts in and whether results are allowed, and can limit its commands in Discord's server settings.
      Discord's own terms apply as well. Removing the bot from a server, or the app from your account, stops it.
    </p>

    <h3>Your account</h3>
    <p>
      You can delete your account and all its data at any time on the account page. We may rename, reset or delete players
      and accounts that break these terms, and may block access to stop abuse, without notice.
    </p>

    <h3>Liability</h3>
    <p>
      The service is provided as is, without warranty. We are liable without limit only for intent and gross negligence,
      and for injury to life, body or health. For slight negligence we are only liable for breach of an essential
      obligation, limited to the damage that was foreseeable and typical. Otherwise liability is excluded, as far as the
      law allows.
    </p>

    <h3>Content and data</h3>
    <p>
      Anime data comes from anime-offline-database and AniList, cover images from MyAnimeList and AniList; they belong to
      their owners. The source code is MIT licensed. How we handle your data is in the
      <a routerLink="/privacy">privacy policy</a>.
    </p>

    <h3>Changes</h3>
    <p>
      These terms can change. The version on this page applies; if a change matters for you, we'll say so on the site.
      If you don't agree, stop using the service and delete your account.
    </p>

    <h3>Law</h3>
    <p>
      German law applies. If you use the service as a consumer in the EU, the mandatory consumer protection of your country
      stays in effect. If a clause is invalid, the rest still applies. Questions: webmaster[at]aris.moe.
    </p>

    <p class="note">Last updated 8 December 2026.</p>
  `,
  styles: `
    h3 { font-size: 1rem; margin: 1.25rem 0 0.25rem; }
    li { margin: 0.25rem 0; }
    .note { margin-top: 1.5rem; font-size: 0.9rem; color: var(--muted); }
  `,
})
export class TermsPage {}
