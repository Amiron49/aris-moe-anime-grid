import { Injectable } from '@angular/core';
import { AnonymousAuthenticationProvider, DateOnly } from '@microsoft/kiota-abstractions';
import { FetchRequestAdapter } from '@microsoft/kiota-http-fetchlibrary';
import { AnimeGridClient, createAnimeGridClient } from '../api/animeGridClient';
import {
  AccountDto,
  AnimeSearchResultDto,
  DiscordLinkPreviewDto,
  DiscordStatusDto,
  ArchiveDto,
  LeaderboardDto,
  LeaderboardPeriod,
  PlayerStatsDto,
  GridStateDto,
  RevealDto,
  SetCellResponse,
} from '../api/models';

/**
 * The only way the app talks to the backend. Wraps the generated Kiota client.
 * Requests are same-origin, so the player cookie is sent automatically.
 */
@Injectable({ providedIn: 'root' })
export class ApiService {
  private readonly client: AnimeGridClient;

  constructor() {
    const adapter = new FetchRequestAdapter(new AnonymousAuthenticationProvider());
    adapter.baseUrl = globalThis.location?.origin ?? '';
    this.client = createAnimeGridClient(adapter);
  }

  async getGrid(date?: string): Promise<GridStateDto> {
    const grid = await this.client.dailyAnimeGrid.get({
      queryParameters: { date: toDateOnly(date) },
    });
    if (!grid) throw new Error('The server sent no grid.');
    return grid;
  }

  async setCell(index: number, animeId: number, date?: string): Promise<SetCellResponse> {
    const response = await this.client.dailyAnimeGrid.setCell.post({
      index,
      animeId,
      date: toDateOnly(date) ?? null,
    });
    if (!response) throw new Error('The server sent no answer.');
    return response;
  }

  async giveUp(date?: string): Promise<GridStateDto> {
    const grid = await this.client.dailyAnimeGrid.giveUp.post({ date: toDateOnly(date) ?? null });
    if (!grid) throw new Error('The server sent no grid.');
    return grid;
  }

  async reveal(date?: string): Promise<RevealDto> {
    const reveal = await this.client.dailyAnimeGrid.reveal.get({
      queryParameters: { date: toDateOnly(date) },
    });
    if (!reveal) throw new Error('The server sent no answers.');
    return reveal;
  }

  async stats(): Promise<PlayerStatsDto> {
    const stats = await this.client.players.me.stats.get();
    if (!stats) throw new Error('The server sent no stats.');
    return stats;
  }

  async archive(from?: string, to?: string): Promise<ArchiveDto> {
    const archive = await this.client.dailyAnimeGrid.archive.get({
      queryParameters: { from: toDateOnly(from), to: toDateOnly(to) },
    });
    if (!archive) throw new Error('The server sent no archive.');
    return archive;
  }

  async account(): Promise<AccountDto> {
    const account = await this.client.players.me.account.get();
    if (!account) throw new Error('The server sent no account.');
    return account;
  }

  async setDisplayName(displayName: string): Promise<AccountDto> {
    const account = await this.client.players.me.account.displayName.put({ displayName });
    if (!account) throw new Error('The server sent no account.');
    return account;
  }

  async removePasskey(id: string): Promise<AccountDto> {
    const account = await this.client.players.me.account.passkeys.byId(id).delete();
    if (!account) throw new Error('The server sent no account.');
    return account;
  }

  async removeLogin(provider: string): Promise<AccountDto> {
    const account = await this.client.players.me.account.logins.byProvider(provider).delete();
    if (!account) throw new Error('The server sent no account.');
    return account;
  }

  async logout(): Promise<void> {
    await this.client.auth.logout.post();
  }

  async leaderboard(period: LeaderboardPeriod, date?: string): Promise<LeaderboardDto> {
    const board = await this.client.dailyAnimeGrid.leaderboard.get({
      queryParameters: { period, date: toDateOnly(date) },
    });
    if (!board) throw new Error('The server sent no leaderboard.');
    return board;
  }

  async discordLinkPreview(token: string): Promise<DiscordLinkPreviewDto> {
    const preview = await this.client.discord.link.get({ queryParameters: { token } });
    if (!preview) throw new Error('The server sent no link.');
    return preview;
  }

  async linkDiscord(token: string): Promise<DiscordStatusDto> {
    const status = await this.client.discord.link.post({ token });
    if (!status) throw new Error('The server sent no answer.');
    return status;
  }

  async discordStatus(): Promise<DiscordStatusDto> {
    const status = await this.client.discord.me.get();
    if (!status) throw new Error('The server sent no answer.');
    return status;
  }

  async unlinkDiscord(): Promise<DiscordStatusDto> {
    const status = await this.client.discord.me.delete();
    if (!status) throw new Error('The server sent no answer.');
    return status;
  }

  /** Deletes the player and all their data; the server also removes the cookie. */
  async deleteMe(): Promise<void> {
    await this.client.players.me.delete();
  }

  async search(query: string, date?: string, max = 10): Promise<AnimeSearchResultDto[]> {
    return (
      (await this.client.anime.search.get({
        queryParameters: { q: query, max, date: toDateOnly(date) },
      })) ?? []
    );
  }
}

/** Download link for the player's data export (a plain navigation, so the browser saves the file). */
export const exportUrl = '/players/me/export';

function toDateOnly(date?: string): DateOnly | undefined {
  return date ? (DateOnly.parse(date) ?? undefined) : undefined;
}

/** Where the browser goes to log in with AniList or MyAnimeList. */
export const externalLoginUrl = (provider: string) => `/auth/external/${encodeURIComponent(provider)}`;

/** The message of an error response, or a generic one. */
export function errorMessage(error: unknown): string {
  const e = error as { messageEscaped?: string; responseStatusCode?: number; message?: string; detail?: string | null };
  if (e?.detail) return e.detail;
  if (e?.messageEscaped) return e.messageEscaped;
  if (e?.responseStatusCode) return `The server answered with ${e.responseStatusCode}.`;
  return 'Could not reach the server.';
}
