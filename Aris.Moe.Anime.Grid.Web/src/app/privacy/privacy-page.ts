import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { ApiService, errorMessage, exportUrl } from '../core/api.service';

@Component({
  selector: 'app-privacy-page',
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <h2>Privacy</h2>

    <h3>Who runs this site</h3>
    <p>Anime Grid is a hobby project run by the owner of aris.moe. It has no ads and no trackers.</p>

    <h3>What is stored</h3>
    <ul>
      <li>
        <strong>One cookie, <code>ag_player</code>.</strong> It holds a random player ID so the site remembers your
        grids. It is strictly necessary for the game, so there is no consent banner. It expires 400 days after your
        last visit.
      </li>
      <li><strong>Your player record:</strong> the random ID, when you first and last visited.</li>
      <li><strong>Your grids:</strong> which puzzles you opened, the anime you placed, your scores and when you finished.</li>
      <li><strong>Your guesses</strong>, right and wrong, with the time of each.</li>
      <li>
        <strong>If you link Discord:</strong> your Discord user ID and username, and which servers you asked the bot to
        post your results in. Results the bot posts are Discord messages; deleting your data here unlinks Discord but
        doesn't remove messages already posted, so delete those in Discord.
      </li>
    </ul>
    <p>No name, email address, IP address log or device fingerprint is stored with your player record.</p>

    <h3>Why</h3>
    <p>To keep your game between visits and to show your stats and streaks.</p>

    <h3>How long</h3>
    <p>Until you delete it. Players who haven't visited for two years are deleted automatically with all their data.</p>

    <h3>Who sees it</h3>
    <p>
      Only the site itself, and the Discord servers you post results in. Anime data comes from anime-offline-database and AniList; the site asks AniList about
      anime, never about you.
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
    button { min-height: 44px; padding: 0 1rem; font: inherit; border: 1px solid #000; background: #fff; cursor: pointer; }
    button.danger { background: #000; color: #fff; }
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
