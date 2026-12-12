import { ChangeDetectionStrategy, Component, input } from '@angular/core';
import { externalLoginUrl } from '../core/api.service';

/**
 * The AniList and MyAnimeList marks, from Simple Icons (CC0). The names and logos are the trademarks of their owners
 * and are used here only to label the login buttons.
 */
const logos: Record<string, { path: string; color: string }> = {
  AniList: {
    color: '#02A9FF',
    path:
      'M24 17.53v2.421c0 .71-.391 1.101-1.1 1.101h-5l-.057-.165L11.84 3.736c.106-.502.46-.788 1.053-.788h2.422c.71 0 ' +
      '1.1.391 1.1 1.1v12.38H22.9c.71 0 1.1.392 1.1 1.101zM11.034 2.947l6.337 18.104h-4.918l-1.052-3.131H6.019l-1.077 ' +
      '3.131H0L6.361 2.948h4.673zm-.66 10.96-1.69-5.014-1.541 5.015h3.23z',
  },
  MyAnimeList: {
    color: '#2E51A2',
    path:
      'M14.921 6.479c-.82 0-3.683 0-4.947 3.156-.662 1.652-.986 4.812.876 7.886l1.934-1.41s-.767-1.095-1.083-3.191h2.897' +
      'l.022 3.19h2.604V8.835h-2.581v2.043l-2.46-.023s.413-2.408 2.877-2.336h2.454l-.572-2.04ZM0 6.528v9.624h2.348v-5.84' +
      'l2.031 2.664 2.047-2.652v5.828h2.336V6.528H6.437L4.368 9.474 2.31 6.528Zm18.447.022v9.583h5.022L24 14.09h-3.232V6.55Z',
  },
};

const labels: Record<string, string> = { AniList: 'AniList', MyAnimeList: 'MyAnimeList' };

export function providerLabel(provider: string): string {
  return labels[provider] ?? provider;
}

/** One button per configured AniList / MyAnimeList login, each with its site's logo. */
@Component({
  selector: 'app-login-options',
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    @for (p of providers(); track p) {
      <a class="provider" [href]="url(p)">
        @if (logo(p); as l) {
          <svg viewBox="0 0 24 24" aria-hidden="true" focusable="false" [style.fill]="l.color">
            <path [attr.d]="l.path" />
          </svg>
        }
        <span>{{ verb() }} {{ label(p) }}</span>
      </a>
    }
    @if (providers().includes('MyAnimeList')) {
      <p class="note">
        MyAnimeList always asks to allow access to your profile, list and posting; it has no narrower option. This site
        only reads your user ID and name once, and keeps no access to your account.
      </p>
    }
  `,
  styles: `
    :host { display: flex; flex-direction: column; gap: 0.5rem; }
    .provider { display: flex; align-items: center; gap: 0.6rem; min-height: 2.75rem; padding: 0.35rem 0.75rem;
      border: 1px solid var(--fg); background: var(--bg); color: var(--fg); text-decoration: none; box-sizing: border-box; }
    .provider:hover { background: var(--surface); }
    svg { width: 1.375rem; height: 1.375rem; flex: none; }
    .note { margin: 0; font-size: 0.8rem; color: var(--muted); }
  `,
})
export class LoginOptions {
  readonly providers = input<string[]>([]);
  /** "Sign in with" or "Sign up with". */
  readonly verb = input('Continue with');
  /** Where to come back to after the login, instead of the account page. */
  readonly returnUrl = input<string | null>(null);

  url(provider: string): string {
    return externalLoginUrl(provider, this.returnUrl());
  }

  label(provider: string): string {
    return providerLabel(provider);
  }

  logo(provider: string): { path: string; color: string } | null {
    return logos[provider] ?? null;
  }
}
