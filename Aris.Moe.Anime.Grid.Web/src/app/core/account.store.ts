import { Injectable, computed, inject, signal } from '@angular/core';
import { AccountDto } from '../api/models';
import { ApiService } from './api.service';

/** The current player's account, shared by the header and the account page. */
@Injectable({ providedIn: 'root' })
export class AccountStore {
  private readonly api = inject(ApiService);

  /** Null until loaded, or when the server could not be reached. */
  readonly account = signal<AccountDto | null>(null);
  /** False until the first refresh has finished, so the header knows whether "null" means "not yet". */
  readonly loaded = signal(false);
  /** True while a refresh is under way. */
  readonly loading = computed(() => this.pending() > 0);
  private readonly pending = signal(0);

  async refresh(): Promise<AccountDto | null> {
    this.pending.update((n) => n + 1);
    try {
      this.account.set(await this.api.account());
    } catch {
      this.account.set(null);
    } finally {
      this.pending.update((n) => n - 1);
      this.loaded.set(true);
    }
    return this.account();
  }

  set(account: AccountDto | null | undefined): void {
    this.account.set(account ?? null);
  }
}
