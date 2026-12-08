import { Injectable } from '@angular/core';
import { AnonymousAuthenticationProvider, DateOnly } from '@microsoft/kiota-abstractions';
import { FetchRequestAdapter } from '@microsoft/kiota-http-fetchlibrary';
import { AnimeGridClient, createAnimeGridClient } from '../api/animeGridClient';
import {
  AnimeSearchResultDto,
  ArchiveDto,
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

/** The message of an error response, or a generic one. */
export function errorMessage(error: unknown): string {
  const e = error as { messageEscaped?: string; responseStatusCode?: number; message?: string };
  if (e?.messageEscaped) return e.messageEscaped;
  if (e?.responseStatusCode) return `The server answered with ${e.responseStatusCode}.`;
  return 'Could not reach the server.';
}
