import { Component, computed, inject } from '@angular/core';
import { RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { AccountStore } from './core/account.store';
import { ThemeSwitch } from './core/theme-switch';
import { HowToPlay, HowToPlayDialog } from './help/how-to-play';

@Component({
  imports: [RouterOutlet, RouterLink, RouterLinkActive, ThemeSwitch, HowToPlayDialog],
  selector: 'app-root',
  styleUrl: './app.css',
  templateUrl: './app.html',
})
export class App {
  private readonly store = inject(AccountStore);
  protected readonly howToPlay = inject(HowToPlay);

  /** The account page once signed in, otherwise the sign-in page. */
  readonly accountLink = computed(() => (this.store.account()?.signedIn ? '/account' : '/signin'));
  /** The display name once signed in, otherwise an invitation to sign in. */
  readonly accountLabel = computed(() => {
    const account = this.store.account();
    return account?.signedIn ? (account.displayName ?? 'Account') : 'Sign in';
  });

  readonly isAdmin = computed(() => this.store.account()?.isAdmin === true);

  constructor() {
    void this.store.refresh();
  }
}
