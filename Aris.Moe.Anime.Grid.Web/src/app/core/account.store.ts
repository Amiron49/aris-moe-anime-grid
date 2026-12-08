import { Injectable, inject, signal } from '@angular/core';
import { AccountDto } from '../api/models';
import { ApiService } from './api.service';

/** The current player's account, shared by the header and the account page. */
@Injectable({ providedIn: 'root' })
export class AccountStore {
  private readonly api = inject(ApiService);

  /** Null until loaded, or when the server could not be reached. */
  readonly account = signal<AccountDto | null>(null);

  async refresh(): Promise<AccountDto | null> {
    try {
      this.account.set(await this.api.account());
    } catch {
      this.account.set(null);
    }
    return this.account();
  }

  set(account: AccountDto | null | undefined): void {
    this.account.set(account ?? null);
  }
}
