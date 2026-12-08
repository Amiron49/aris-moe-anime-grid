import { Injectable, signal } from '@angular/core';

/** Auto follows the device's light or dark setting; Light and Dark are the player's own pick. */
export type Theme = 'auto' | 'light' | 'dark';

const cookieName = 'theme';
const oneYear = 60 * 60 * 24 * 365;

/** The picked theme from the cookie, or Auto when there is none. */
export function readTheme(cookie = globalThis.document?.cookie ?? ''): Theme {
  const match = /(?:^|; )theme=(light|dark)(?:;|$)/.exec(cookie);
  return (match?.[1] as Theme | undefined) ?? 'auto';
}

/**
 * The colour theme. A picked Light or Dark is kept in a cookie, so index.html can apply it before the page draws;
 * going back to Auto removes the cookie.
 */
@Injectable({ providedIn: 'root' })
export class ThemeService {
  readonly theme = signal<Theme>(readTheme());

  set(theme: Theme): void {
    this.theme.set(theme);
    const root = globalThis.document?.documentElement;
    if (theme === 'auto') {
      root?.removeAttribute('data-theme');
      document.cookie = `${cookieName}=; Path=/; Max-Age=0; SameSite=Lax`;
    } else {
      root?.setAttribute('data-theme', theme);
      document.cookie = `${cookieName}=${theme}; Path=/; Max-Age=${oneYear}; SameSite=Lax`;
    }
  }
}
