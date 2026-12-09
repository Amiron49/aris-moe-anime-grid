import { Component, computed, inject, signal } from '@angular/core';
import { ApiService } from './core/api.service';
import { RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { AccountStore } from './core/account.store';
import { ThemeSwitch } from './core/theme-switch';
import { HowToPlay, HowToPlayDialog } from './help/how-to-play';
import { Skeleton } from './shared/skeleton';

@Component({
  imports: [RouterOutlet, RouterLink, RouterLinkActive, ThemeSwitch, HowToPlayDialog, Skeleton],
  selector: 'app-root',
  styleUrl: './app.css',
  templateUrl: './app.html',
  host: {
    '(document:click)': 'menuOpen.set(false)',
    '(document:keydown.escape)': 'menuOpen.set(false)',
  },
})
export class App {
  private readonly store = inject(AccountStore);
  protected readonly howToPlay = inject(HowToPlay);
  private readonly api = inject(ApiService);
  /** The running release, shown in the footer. */
  protected readonly version = signal<string | null>(null);

  /** The account page once signed in, otherwise the sign-in page. */
  readonly accountLink = computed(() => (this.store.account()?.signedIn ? '/account' : '/signin'));
  /** The display name once signed in, otherwise an invitation to sign in. */
  readonly accountLabel = computed(() => {
    const account = this.store.account();
    return account?.signedIn ? (account.displayName ?? 'Account') : 'Sign in';
  });

  /** Until the account is known the header can't tell "Sign in" from a name, so it shows a stand-in. */
  readonly accountKnown = computed(() => this.store.loaded());

  readonly isAdmin = computed(() => this.store.account()?.isAdmin === true);

  /** On phones the links other than Today sit in a menu behind a button; any click elsewhere, or a link in it, closes it. */
  protected readonly menuOpen = signal(false);

  protected toggleMenu(event: Event): void {
    event.stopPropagation();
    this.menuOpen.update((open) => !open);
  }

  constructor() {
    void this.store.refresh();
    this.api.version?.().then((v) => this.version.set(v), () => undefined);
  }
}
