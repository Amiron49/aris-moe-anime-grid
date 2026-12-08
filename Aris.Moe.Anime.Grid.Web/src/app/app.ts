import { Component, computed, inject } from '@angular/core';
import { RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { AccountStore } from './core/account.store';
import { ThemeSwitch } from './core/theme-switch';

@Component({
  imports: [RouterOutlet, RouterLink, RouterLinkActive, ThemeSwitch],
  selector: 'app-root',
  styleUrl: './app.css',
  templateUrl: './app.html',
})
export class App {
  private readonly store = inject(AccountStore);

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
