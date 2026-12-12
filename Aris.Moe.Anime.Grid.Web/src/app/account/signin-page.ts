import { ChangeDetectionStrategy, Component, OnInit, computed, inject, input, signal } from '@angular/core';
import { Router, RouterLink } from '@angular/router';
import { AccountStore } from '../core/account.store';
import { errorMessage, safeReturnUrl } from '../core/api.service';
import { passkeysSupported, signInWithPasskey } from '../core/passkeys';
import { LoginOptions } from './login-options';

/** Signing in: passkey first, then AniList and MyAnimeList. The only page that links to registration. */
@Component({
  selector: 'app-signin-page',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [RouterLink, LoginOptions],
  template: `
    <h2>Sign in</h2>
    @if (problem()) {
      <p class="problem" role="alert">{{ problem() }}</p>
    }

    @if (account()?.signedIn) {
      <p>
        You're signed in as <strong>{{ account()!.displayName }}</strong>.
        @if (back(); as url) {
          <a [href]="url">Continue</a>
        } @else {
          <a routerLink="/account">Go to your account</a>
        }
      </p>
    } @else {
      <div class="box">
        @if (supported) {
          <button type="button" class="primary" (click)="signIn()" [disabled]="busy()">Sign in with a passkey</button>
        } @else {
          <p class="note">This browser doesn't support passkeys.</p>
        }

        @if (providers().length > 0) {
          <p class="or"><span>or</span></p>
          <app-login-options [providers]="providers()" verb="Sign in with" [returnUrl]="back()" />
        }
      </div>

      <p class="register">No account yet? <a routerLink="/register">Register</a></p>
      <p class="note">
        Signing in on a device you played on anonymously adds those grids to your account.
      </p>
    }
  `,
  styles: `
    .box { display: flex; flex-direction: column; gap: 0.5rem; max-width: 22rem; }
    .primary { font: inherit; min-height: 2.75rem; padding: 0.35rem 0.75rem; border: 1px solid var(--fg); background: var(--fg);
      color: var(--bg); cursor: pointer; }
    .primary:disabled { opacity: 0.5; cursor: default; }
    .or { display: flex; align-items: center; gap: 0.75rem; margin: 0.5rem 0; color: var(--muted); font-size: 0.9rem; }
    .or::before, .or::after { content: ''; flex: 1; border-top: 1px solid var(--line); }
    .register { margin-top: 1.25rem; }
    .note { font-size: 0.85rem; color: var(--muted); }
    .problem { border: 2px solid var(--danger); padding: 0.5rem; }
  `,
})
export class SignInPage implements OnInit {
  private readonly store = inject(AccountStore);
  private readonly router = inject(Router);

  /** Where to go after signing in, e.g. back to a Discord link. Only paths on this site. */
  readonly returnUrl = input<string>();
  readonly back = computed(() => safeReturnUrl(this.returnUrl()));

  readonly account = computed(() => this.store.account());
  readonly providers = computed(() => this.store.account()?.providers ?? []);
  readonly busy = signal(false);
  readonly problem = signal<string | null>(null);
  readonly supported = passkeysSupported();

  async ngOnInit(): Promise<void> {
    await this.store.refresh();
  }

  async signIn(): Promise<void> {
    this.busy.set(true);
    this.problem.set(null);
    try {
      const result = await signInWithPasskey();
      this.store.set(result.account);
      const back = this.back();
      if (back) {
        await this.router.navigateByUrl(back);
        return;
      }
      await this.router.navigate(['/account'], {
        queryParams: { signedIn: 'passkey', merged: result.mergedGrids || null },
      });
    } catch (e) {
      this.problem.set(e instanceof Error && !('responseStatusCode' in e) ? e.message : errorMessage(e));
    } finally {
      this.busy.set(false);
    }
  }
}
