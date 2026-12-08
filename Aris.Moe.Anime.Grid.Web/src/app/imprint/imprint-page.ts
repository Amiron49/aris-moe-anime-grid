import { ChangeDetectionStrategy, Component } from '@angular/core';
import { RouterLink } from '@angular/router';

/** The Impressum German law asks for (§ 5 DDG), with the same details as the aris.moe blog. */
@Component({
  selector: 'app-imprint-page',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [RouterLink],
  template: `
    <h2 lang="de">Impressum</h2>
    <div lang="de">
      <h3>Angaben gemäß § 5 DDG</h3>
      <address>
        Mir-Aris Nourbakhsh<br />
        Glockenhofstraße 37<br />
        90478 Nürnberg<br />
        Deutschland
      </address>

      <h3>Kontakt</h3>
      <p>E-Mail: webmaster[ät]aris.moe</p>

      <h3>Verantwortlich für den Inhalt nach § 18 Abs. 2 MStV</h3>
      <address>
        Mir-Aris Nourbakhsh<br />
        Glockenhofstraße 37<br />
        90478 Nürnberg
      </address>
    </div>

    <p class="note">
      This is the legal notice German law requires. Anime Grid is a private, non-commercial hobby project. How your data
      is handled is in the <a routerLink="/privacy">privacy policy</a>.
    </p>
  `,
  styles: `
    h3 { font-size: 1rem; margin: 1.25rem 0 0.25rem; }
    address { font-style: normal; }
    .note { margin-top: 1.5rem; font-size: 0.9rem; color: var(--muted); }
  `,
})
export class ImprintPage {}
