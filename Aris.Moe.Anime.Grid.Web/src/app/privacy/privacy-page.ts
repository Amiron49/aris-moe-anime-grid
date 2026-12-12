import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { ApiService, errorMessage, exportUrl } from '../core/api.service';

@Component({
  selector: 'app-privacy-page',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [RouterLink],
  template: `
    <h2>Privacy</h2>
    <p>
      This page explains what Anime Grid stores about you, why, and what you can do about it, as the GDPR requires. The
      short version: one cookie, no ads, no analytics, no tracking, and you can download or delete everything below.
    </p>

    <h3>Who is responsible</h3>
    <p>
      Mir-Aris Nourbakhsh, Glockenhofstraße 37, 90478 Nürnberg, Germany. Email: webmaster [at] aris.moe. See also the
      <a routerLink="/imprint">imprint</a>. Anime Grid is a private hobby project; there is no data protection officer.
    </p>

    <h3>Hosting</h3>
    <p>
      The site runs on a virtual server rented from netcup GmbH, Daimlerstraße 25, 76185 Karlsruhe, Germany, in a data
      centre in Germany. netcup processes the data below only on our behalf, under a data processing agreement
      (Art. 28 GDPR).
    </p>

    <h3>Every visit: addresses and logs</h3>
    <ul>
      <li>
        Your browser sends your IP address with every request. The app uses it, kept in memory for about a minute and
        never written to disk, to limit how many requests one address can make, so the site stays up for everyone
        (Art. 6(1)(f) GDPR, our legitimate interest in a working, abuse-free site).
      </li>
      <li>
        The app's own logs record errors and warnings, without IP addresses. The server keeps no access logs: neither
        the app nor the web server in front of it writes down who visited.
      </li>
      <li>
        <strong>Cover images</strong> are loaded by your browser directly from the image servers of MyAnimeList
        (cdn.myanimelist.net) and AniList (s4.anilist.co), not through this site. Like any web server, they see your
        IP address and your browser's user agent when your browser fetches an image; their own privacy policies apply.
        The site tells your browser not to send them which page you were on (no referrer). We show these images so you
        can recognize the anime (Art. 6(1)(f) GDPR).
      </li>
    </ul>

    <h3>Cookies</h3>
    <p>
      <strong><code>ag_player</code></strong> holds a random player ID, signed so it can't be forged, so the site
      remembers your grids, and your account if you have one. It is strictly necessary for the game you asked to play
      (§ 25(2) no. 2 TDDDG), so there is no consent banner. It expires 400 days after your last visit. While you sign in
      with AniList or MyAnimeList, a short-lived cookie protects that sign-in and is deleted right after.
    </p>
    <p>
      <strong><code>theme</code></strong> is only set if you pick Light or Dark at the bottom of the page, and holds
      just that choice so the page opens in it. It lasts a year and is removed when you switch back to Auto. Nothing else
      is stored in your browser.
    </p>

    <h3>What the game stores</h3>
    <ul>
      <li><strong>Your player record:</strong> the random ID, when you first and last visited, and a display name if you set one.</li>
      <li><strong>Your grids:</strong> which puzzles you opened, the anime you placed, your scores and when you finished.</li>
      <li><strong>Your guesses</strong>, right and wrong, with the time of each.</li>
    </ul>
    <p>
      This is needed to provide the game, your stats and streaks (Art. 6(1)(b) GDPR). Leaderboards are public: if you
      set a display name, it appears there with your scores.
    </p>
    <p>
      Each finished grid gets a share link, shown only to you. Anyone you give it to sees the date, your
      score, mistakes and guesses and the rarity of each cell, plus your display name if you have an account. The anime
      you picked stay hidden unless they finished that day's grid themselves. The link stops working when you delete
      your data.
    </p>

    <h3>Accounts (optional)</h3>
    <ul>
      <li>
        <strong>Passkeys:</strong> the site stores the passkey's ID and public key, so it can check you're you. Your
        fingerprint, face or PIN never leave your device.
      </li>
      <li>
        <strong>AniList or MyAnimeList sign-in:</strong> you're sent to AniList or MyAnimeList (MyAnimeList Co., Ltd.,
        Japan) to sign in. The site then reads only your user ID and name there, once, and stores them to recognize you
        next time. It keeps no access tokens, so it can't see or change anything else on your account afterwards.
        MyAnimeList's consent screen lists profile, list and posting access anyway, because MyAnimeList offers no
        narrower permission; none of that is used. Their own privacy policies apply on their sites.
      </li>
    </ul>
    <p>
      You create an account to keep your game across devices (Art. 6(1)(b) GDPR). Signing out keeps the account;
      deleting your data below removes it.
    </p>

    <h3>Discord (optional)</h3>
    <p>
      If you link Discord, the site stores your Discord user ID and username, and which servers you asked the bot to
      post your results in. The bot then posts your results there on your request: Discord Inc. (USA) receives those
      messages and handles them under its own privacy policy, including transfers to the USA. Deleting your data here
      unlinks Discord but doesn't remove messages already posted, so delete those in Discord (Art. 6(1)(b) GDPR).
    </p>

    <h3>Other services</h3>
    <p>
      The site downloads anime data from anime-offline-database (on GitHub) and popularity rankings from AniList. Those
      requests come from the server and contain nothing about you. There are no ads, analytics, fonts or scripts from
      other sites.
    </p>

    <h3>Replicated copy of the database</h3>
    <p>
      The database is continuously copied to object storage, so the site can be restored if the server breaks. This is
      a replica, not an archive: changes, deletions included, are streamed to it within seconds, and it keeps at most
      24 hours of history. Data you delete is therefore gone from the copy within 24 hours. The copy is stored with
      Cloudflare R2 (Cloudflare, Inc., 101 Townsend St, San Francisco, CA 94107, USA) in its EU jurisdiction, so it is
      kept in data centres in the EU, under Cloudflare's data processing agreement (Art. 28 GDPR). Because Cloudflare
      is a US company, US authorities could in principle request access; Cloudflare is certified under the EU-US Data
      Privacy Framework, and its agreement includes the EU standard contractual clauses (Art. 45 and 46 GDPR).
    </p>

    <h3>How long</h3>
    <p>
      Until you delete it. Players without an account who haven't visited for two years are deleted automatically with
      all their data. Accounts stay until you delete them. Practice grids, with everything played on them, are deleted
      24 hours after they were made. The replicated copy follows within 24 hours.
    </p>

    <h3>Your rights</h3>
    <p>
      You can see your data (Art. 15), have it corrected (Art. 16) or deleted (Art. 17), restrict its processing
      (Art. 18), take it with you (Art. 20) and object to processing based on legitimate interest (Art. 21). Download and
      delete work right here; for anything else, email us. You can also complain to a data protection authority, for
      example the Bayerisches Landesamt für Datenschutzaufsicht (BayLDA), Promenade 18, 91522 Ansbach.
    </p>

    <h3>Your data</h3>
    <p><a [href]="exportUrl" download>Download all your data</a> as a JSON file.</p>
    @if (deleted()) {
      <p role="status"><strong>Your data has been deleted.</strong> A new visit starts with a fresh player.</p>
    } @else if (confirming()) {
      <p>This deletes your player, all your grids and guesses, and the cookie. It can't be undone.</p>
      <div class="actions">
        <button type="button" class="danger" (click)="delete()" [disabled]="busy()">Yes, delete everything</button>
        <button type="button" (click)="confirming.set(false)">Cancel</button>
      </div>
    } @else {
      <button type="button" (click)="confirming.set(true)">Delete all my data</button>
    }
    @if (error()) {
      <p role="alert">{{ error() }}</p>
    }
  `,
  styles: `
    h3 { font-size: 1rem; margin: 1.25rem 0 0.25rem; }
    button { min-height: 2.75rem; padding: 0 1rem; font: inherit; border: 1px solid var(--fg); background: var(--bg); cursor: pointer; }
    button.danger { background: var(--fg); color: var(--bg); }
    .actions { display: flex; gap: 0.5rem; flex-wrap: wrap; }
  `,
})
export class PrivacyPage {
  private readonly api = inject(ApiService);

  protected readonly exportUrl = exportUrl;
  protected readonly confirming = signal(false);
  protected readonly busy = signal(false);
  protected readonly deleted = signal(false);
  protected readonly error = signal<string | null>(null);

  protected async delete(): Promise<void> {
    this.busy.set(true);
    this.error.set(null);
    try {
      await this.api.deleteMe();
      this.deleted.set(true);
    } catch (e) {
      this.error.set(errorMessage(e));
    } finally {
      this.busy.set(false);
      this.confirming.set(false);
    }
  }
}
