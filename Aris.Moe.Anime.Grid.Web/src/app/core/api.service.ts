import { Injectable } from '@angular/core';
import { AnonymousAuthenticationProvider, DateOnly } from '@microsoft/kiota-abstractions';
import { FetchRequestAdapter } from '@microsoft/kiota-http-fetchlibrary';
import { AnimeGridClient, createAnimeGridClient } from '../api/animeGridClient';
import {
  AccountDto,
  AdminAnimeDto,
  AdminAnimeSearchResultDto,
  AdminCustomGridDto,
  AdminDailyPreviewDto,
  AdminPlayerDto,
  AdminPlayerFilter,
  AdminPlayerListDto,
  AdminStatsDto,
  AnimeSearchResultDto,
  GridGenerationMode,
  DiscordLinkPreviewDto,
  DiscordStatusDto,
  ArchiveDto,
  LeaderboardDto,
  LeaderboardPeriod,
  PlayerStatsDto,
  GridStateDto,
  RevealDto,
  ScoreRecalculationStatusDto,
  SetCellResponse,
  SharedResultDto,
} from '../api/models';

/** How an admin wants a new grid generated. */
export interface PuzzleGeneration {
  /** Normal, or Hardest: the hardest grid that still keeps every cell limit. */
  mode: GridGenerationMode;
  /** Cell minimum for this grid instead of the configured one. */
  minMatches?: number;
}

/** Query parameters for generate and replace; the defaults are left out. */
function generationParameters(generation?: PuzzleGeneration): { mode?: GridGenerationMode; minMatches?: number } {
  return {
    mode: generation && generation.mode !== 'Normal' ? generation.mode : undefined,
    minMatches: generation?.minMatches,
  };
}

/** What a custom grid should be like. */
export interface CustomGridRequest extends PuzzleGeneration {
  /** Shown to players above the grid. */
  name?: string;
}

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

  /** A day's grid (today without a date), or the custom grid of a link. */
  async getGrid(date?: string, link?: string): Promise<GridStateDto> {
    const grid = await this.client.dailyAnimeGrid.get({
      queryParameters: link ? { link } : { date: toDateOnly(date) },
    });
    if (!grid) throw new Error('The server sent no grid.');
    return grid;
  }

  async setCell(index: number, animeId: number, date?: string, link?: string): Promise<SetCellResponse> {
    const response = await this.client.dailyAnimeGrid.setCell.post({
      index,
      animeId,
      date: link ? null : (toDateOnly(date) ?? null),
      link: link ?? null,
    });
    if (!response) throw new Error('The server sent no answer.');
    return response;
  }

  async giveUp(date?: string, link?: string): Promise<GridStateDto> {
    const grid = await this.client.dailyAnimeGrid.giveUp.post({
      date: link ? null : (toDateOnly(date) ?? null),
      link: link ?? null,
    });
    if (!grid) throw new Error('The server sent no grid.');
    return grid;
  }

  async reveal(date?: string, link?: string): Promise<RevealDto> {
    const reveal = await this.client.dailyAnimeGrid.reveal.get({
      queryParameters: link ? { link } : { date: toDateOnly(date) },
    });
    if (!reveal) throw new Error('The server sent no answers.');
    return reveal;
  }

  async sharedResult(shareId: string): Promise<SharedResultDto> {
    const result = await this.client.shared.byShareId(shareId).get();
    if (!result) throw new Error('The server sent no result.');
    return result;
  }

  /** The running release, like 2026.12.08.1 ("dev" for local builds). */
  async version(): Promise<string> {
    return (await this.client.meta.version.get())?.version ?? 'dev';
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

  /** Makes the signed-in account an admin, given the server's admin key. */
  async claimAdmin(key: string): Promise<AccountDto> {
    const account = await this.client.admin.claim.post({ headers: { 'X-Admin-Key': key } });
    if (!account) throw new Error('The server sent no account.');
    return account;
  }

  async adminStats(): Promise<AdminStatsDto> {
    const stats = await this.client.admin.stats.get();
    if (!stats) throw new Error('The server sent no stats.');
    return stats;
  }

  async adminPlayers(q: string, filter: AdminPlayerFilter, page: number, pageSize = 25): Promise<AdminPlayerListDto> {
    const list = await this.client.admin.players.get({
      queryParameters: { q: q || undefined, filter, page, pageSize },
    });
    if (!list) throw new Error('The server sent no players.');
    return list;
  }

  async setAdmin(id: string, isAdmin: boolean): Promise<AdminPlayerDto> {
    const player = await this.client.admin.players.byId(id).admin.put({ isAdmin });
    if (!player) throw new Error('The server sent no player.');
    return player;
  }

  async deletePlayer(id: string): Promise<void> {
    await this.client.admin.players.byId(id).delete();
  }

  /** Any anime, playable or not, by ID, MyAnimeList/AniList link, or part of a title or synonym. */
  async adminAnimeSearch(q: string, max = 25): Promise<AdminAnimeSearchResultDto[]> {
    return (await this.client.admin.anime.get({ queryParameters: { q, max } })) ?? [];
  }

  /** Everything the server knows about one anime. */
  async adminAnime(id: number): Promise<AdminAnimeDto> {
    const anime = await this.client.admin.anime.byId(id).get();
    if (!anime) throw new Error('The server sent no anime.');
    return anime;
  }

  async adminPuzzles(from: string, to: string): Promise<AdminDailyPreviewDto[]> {
    return (
      (await this.client.admin.daily.get({ queryParameters: { from: toDateOnly(from), to: toDateOnly(to) } })) ?? []
    );
  }

  async generatePuzzle(date: string, generation?: PuzzleGeneration): Promise<AdminDailyPreviewDto> {
    const puzzle = await this.client.admin.daily
      .byDate(DateOnly.parse(date)!)
      .generate.post({ queryParameters: generationParameters(generation) });
    if (!puzzle) throw new Error('The server sent no grid.');
    return puzzle;
  }

  /** With force, a grid that has been played is replaced too, and its plays are voided. */
  async replacePuzzle(date: string, force = false, generation?: PuzzleGeneration): Promise<AdminDailyPreviewDto> {
    const puzzle = await this.client.admin.daily
      .byDate(DateOnly.parse(date)!)
      .replace.put({ queryParameters: { force: force || undefined, ...generationParameters(generation) } });
    if (!puzzle) throw new Error('The server sent no grid.');
    return puzzle;
  }

  /** The running or last recalculation of stored cell scores. */
  async scoreRecalculation(): Promise<ScoreRecalculationStatusDto> {
    const status = await this.client.admin.scores.recalculation.get();
    if (!status) throw new Error('The server sent no status.');
    return status;
  }

  /** Starts recalculating every stored cell score in the background. Fails with 409 while one is running. */
  async startScoreRecalculation(): Promise<ScoreRecalculationStatusDto> {
    const status = await this.client.admin.scores.recalculation.post();
    if (!status) throw new Error('The server sent no status.');
    return status;
  }

  /** Custom grids (not tied to a day, shared by link), newest first. */
  async customGrids(): Promise<AdminCustomGridDto[]> {
    return (await this.client.admin.grids.get()) ?? [];
  }

  async createCustomGrid(request: CustomGridRequest): Promise<AdminCustomGridDto> {
    const grid = await this.client.admin.grids.post({
      mode: request.mode,
      minMatches: request.minMatches ?? null,
      name: request.name?.trim() || null,
    });
    if (!grid) throw new Error('The server sent no grid.');
    return grid;
  }

  /** Takes a custom grid down; its link stops working. */
  async deleteCustomGrid(id: string): Promise<void> {
    await this.client.admin.grids.byId(id).delete();
  }

  /** The first puzzle date players can see (yyyy-mm-dd), or null when every date is visible. */
  async launchCutoff(): Promise<string | null> {
    const cutoff = await this.client.admin.launchCutoff.get();
    return cutoff?.firstVisibleDate?.toString() ?? null;
  }

  async setLaunchCutoff(date: string | null): Promise<string | null> {
    const cutoff = await this.client.admin.launchCutoff.put({
      firstVisibleDate: date ? DateOnly.parse(date) : null,
    });
    return cutoff?.firstVisibleDate?.toString() ?? null;
  }

  /** Deletes the player and all their data; the server also removes the cookie. */
  async deleteMe(): Promise<void> {
    await this.client.players.me.delete();
  }

  async search(query: string, date?: string, max = 10, link?: string): Promise<AnimeSearchResultDto[]> {
    return (
      (await this.client.anime.search.get({
        queryParameters: link ? { q: query, max, link } : { q: query, max, date: toDateOnly(date) },
      })) ?? []
    );
  }
}

/** Download link for the player's data export (a plain navigation, so the browser saves the file). */
export const exportUrl = '/players/me/export';

function toDateOnly(date?: string): DateOnly | undefined {
  return date ? (DateOnly.parse(date) ?? undefined) : undefined;
}

/**
 * Where the browser goes to log in with AniList or MyAnimeList. With a return URL (a path on this site) the browser
 * comes back there instead of to the account page.
 */
export function externalLoginUrl(provider: string, returnUrl?: string | null): string {
  const url = `/auth/external/${encodeURIComponent(provider)}`;
  const back = safeReturnUrl(returnUrl);
  return back ? `${url}?returnUrl=${encodeURIComponent(back)}` : url;
}

/** The return URL if it is a path on this site, otherwise null, so a link can't send someone elsewhere after sign-in. */
export function safeReturnUrl(url: string | null | undefined): string | null {
  // Browsers drop tabs and line breaks from URLs, so "/\t/evil.example" would become "//evil.example".
  if (!url || /[\s\u0000-\u001f\u007f]/.test(url)) return null;
  return url.startsWith('/') && !url.startsWith('//') && !url.startsWith('/\\') ? url : null;
}

/** The message of an error response, or a generic one. */
export function errorMessage(error: unknown): string {
  const e = error as { messageEscaped?: string; responseStatusCode?: number; message?: string; detail?: string | null };
  if (e?.detail) return e.detail;
  if (e?.messageEscaped) return e.messageEscaped;
  // Rate limits and the new-player caps answer without a detail the generated client knows how to read.
  if (e?.responseStatusCode === 429) return 'Too many requests from your network. Please try again later.';
  if (e?.responseStatusCode === 503) return "The game isn't taking new players right now. Please try again later.";
  if (e?.responseStatusCode) return `The server answered with ${e.responseStatusCode}.`;
  return 'Could not reach the server.';
}
