import { ChangeDetectionStrategy, Component, OnInit, computed, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { Router, RouterLink } from '@angular/router';
import { AccountStore } from '../core/account.store';
import { errorMessage } from '../core/api.service';
import { createPasskey, passkeysSupported } from '../core/passkeys';
import { LoginOptions } from './login-options';

/** Creating an account: a passkey with a display name, or an AniList / MyAnimeList login. Linked from sign-in only. */
@Component({
  selector: 'app-register-page',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [FormsModule, RouterLink, LoginOptions],
  template: `
    <h2>Register</h2>
    @if (problem()) {
      <p class="problem" role="alert">{{ problem() }}</p>
    }

    @if (account()?.signedIn) {
      <p>You already have an account: <strong>{{ account()!.displayName }}</strong>. <a routerLink="/account">Go to your account</a></p>
    } @else {
      <p>
        An account keeps your grids, stats and streaks on every device and puts you on the
        <a routerLink="/leaderboard">leaderboard</a>. What you played on this device comes along.
      </p>

      <div class="box">
        @if (supported) {
          <form (ngSubmit)="create()" class="column">
            <label for="new-name">Display name</label>
            <input id="new-name" name="newName" [(ngModel)]="nameInput" maxlength="24" autocomplete="nickname"
                   placeholder="3 to 24 characters" />
            <button type="submit" class="primary" [disabled]="busy() || nameInput.trim().length < 3">
              Create with a passkey
            </button>
            <p class="note">A passkey uses your device's fingerprint, face or PIN. There is no password.</p>
          </form>
        } @else {
          <p class="note">This browser doesn't support passkeys.</p>
        }

        @if (providers().length > 0) {
          <p class="or"><span>or</span></p>
          <app-login-options [providers]="providers()" verb="Sign up with" />
          <p class="note">Your display name starts as your name there; you can change it later.</p>
        }
      </div>

      <p class="signin">Already have an account? <a routerLink="/signin">Sign in</a></p>
    }
  `,
  styles: `
    .box { display: flex; flex-direction: column; gap: 0.5rem; max-width: 22rem; }
    .column { display: flex; flex-direction: column; gap: 0.35rem; }
    input { font: inherit; padding: 0.35rem 0.5rem; border: 1px solid var(--fg); min-height: 2.75rem; box-sizing: border-box; }
    .primary { font: inherit; min-height: 2.75rem; padding: 0.35rem 0.75rem; border: 1px solid var(--fg); background: var(--fg);
      color: var(--bg); cursor: pointer; }
    .primary:disabled { opacity: 0.5; cursor: default; }
    .or { display: flex; align-items: center; gap: 0.75rem; margin: 0.5rem 0; color: var(--muted); font-size: 0.9rem; }
    .or::before, .or::after { content: ''; flex: 1; border-top: 1px solid var(--line); }
    .signin { margin-top: 1.25rem; }
    .note { font-size: 0.85rem; color: var(--muted); margin: 0; }
    .problem { border: 2px solid var(--danger); padding: 0.5rem; }
  `,
})
export class RegisterPage implements OnInit {
  private readonly store = inject(AccountStore);
  private readonly router = inject(Router);

  readonly account = computed(() => this.store.account());
  readonly providers = computed(() => this.store.account()?.providers ?? []);
  readonly busy = signal(false);
  readonly problem = signal<string | null>(null);
  readonly supported = passkeysSupported();
  nameInput = '';

  async ngOnInit(): Promise<void> {
    await this.store.refresh();
  }

  async create(): Promise<void> {
    this.busy.set(true);
    this.problem.set(null);
    try {
      this.store.set(await createPasskey(this.nameInput.trim()));
      await this.router.navigate(['/account'], { queryParams: { created: 1 } });
    } catch (e) {
      this.problem.set(e instanceof Error && !('responseStatusCode' in e) ? e.message : errorMessage(e));
    } finally {
      this.busy.set(false);
    }
  }
}
