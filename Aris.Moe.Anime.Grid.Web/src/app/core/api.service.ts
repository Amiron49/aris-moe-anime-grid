import { Injectable } from '@angular/core';
import { AnonymousAuthenticationProvider, DateOnly } from '@microsoft/kiota-abstractions';
import { FetchRequestAdapter } from '@microsoft/kiota-http-fetchlibrary';
import { AnimeGridClient, createAnimeGridClient } from '../api/animeGridClient';
import {
  AccountDto,
  AdminAnimeDto,
  AdminAnimeSearchResultDto,
  AdminDiscordDto,
  AdminNerfClueDto,
  AdminNerfDto,
  AdminDailyPreviewDto,
  AdminPlayerDto,
  AdminPlayerFilter,
  AdminPlayerListDto,
  AdminStatsDto,
  AdminGridDraftDto,
  AdminUnlistedGridDto,
  AnimeSearchResultDto,
  GridGenerationMode,
  DiscordLinkPreviewDto,
  DiscordStatusDto,
  ArchiveDto,
  LeaderboardDto,
  LeaderboardPeriod,
  NerfLevel,
  NerfVoteDto,
  NerfVotesDto,
  PlayerStatsDto,
  PracticeGridDto,
  PracticeOverviewDto,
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

/**
 * Which grid a game request is about: a day's grid (today when no date is given), or an unlisted grid (a special or a
 * practice grid) by the ID from its link (/g/:id). An unlisted grid wins when both are given.
 */
export interface GridRef {
  /** yyyy-mm-dd, for archive plays. */
  date?: string;
  /** The ID from an unlisted grid's link. */
  unlisted?: string;
}

/** Query parameters for generate and replace; the defaults are left out. */
function generationParameters(generation?: PuzzleGeneration): { mode?: GridGenerationMode; minMatches?: number } {
  return {
    mode: generation && generation.mode !== 'Normal' ? generation.mode : undefined,
    minMatches: generation?.minMatches,
  };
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

  async getGrid(ref: GridRef = {}): Promise<GridStateDto> {
    const grid = await this.client.dailyAnimeGrid.get({
      queryParameters: { date: toDateOnly(ref.date), unlisted: ref.unlisted },
    });
    if (!grid) throw new Error('The server sent no grid.');
    return grid;
  }

  async setCell(index: number, animeId: number, ref: GridRef = {}): Promise<SetCellResponse> {
    const response = await this.client.dailyAnimeGrid.setCell.post({
      index,
      animeId,
      date: toDateOnly(ref.date) ?? null,
      unlisted: ref.unlisted ?? null,
    });
    if (!response) throw new Error('The server sent no answer.');
    return response;
  }

  /** Removes the pick from a cell of a practice grid (the only grids whose picks can change). */
  async clearCell(index: number, unlisted: string): Promise<GridStateDto> {
    const grid = await this.client.dailyAnimeGrid.clearCell.post({ index, unlisted });
    if (!grid) throw new Error('The server sent no grid.');
    return grid;
  }

  async giveUp(ref: GridRef = {}): Promise<GridStateDto> {
    const grid = await this.client.dailyAnimeGrid.giveUp.post({
      date: toDateOnly(ref.date) ?? null,
      unlisted: ref.unlisted ?? null,
    });
    if (!grid) throw new Error('The server sent no grid.');
    return grid;
  }

  async reveal(ref: GridRef = {}): Promise<RevealDto> {
    const reveal = await this.client.dailyAnimeGrid.reveal.get({
      queryParameters: { date: toDateOnly(ref.date), unlisted: ref.unlisted },
    });
    if (!reveal) throw new Error('The server sent no answers.');
    return reveal;
  }

  /** The player's practice grids that haven't expired yet, newest first. */
  async practiceGrids(): Promise<PracticeOverviewDto> {
    const overview = await this.client.practice.get();
    if (!overview) throw new Error('The server sent no practice grids.');
    return overview;
  }

  /** Generates a new practice grid for the player, playable through its link ID like a special grid. */
  async createPracticeGrid(): Promise<PracticeGridDto> {
    const grid = await this.client.practice.post();
    if (!grid?.linkId) throw new Error('The server sent no practice grid.');
    return grid;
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

  /** Makes a previewed draft the grid of a day that has none. */
  async generatePuzzle(date: string, draftId: string): Promise<AdminDailyPreviewDto> {
    const puzzle = await this.client.admin.daily
      .byDate(DateOnly.parse(date)!)
      .generate.post({ queryParameters: { draftId } });
    if (!puzzle) throw new Error('The server sent no grid.');
    return puzzle;
  }

  /** Replaces a day's grid with a previewed draft. With force, a played grid is replaced too and its plays are voided. */
  async replacePuzzle(date: string, draftId: string, force = false): Promise<AdminDailyPreviewDto> {
    const puzzle = await this.client.admin.daily
      .byDate(DateOnly.parse(date)!)
      .replace.put({ queryParameters: { draftId, force: force || undefined } });
    if (!puzzle) throw new Error('The server sent no grid.');
    return puzzle;
  }

  /**
   * Generates a draft grid to look at. Nothing is stored until it is kept: for a day (generatePuzzle, replacePuzzle)
   * or as a special grid (createUnlistedGrid). With a date, it avoids the clues of the days around it.
   */
  async draftGrid(date?: string, generation?: PuzzleGeneration): Promise<AdminGridDraftDto> {
    const draft = await this.client.admin.drafts.post({
      queryParameters: { date: toDateOnly(date), ...generationParameters(generation) },
    });
    if (!draft) throw new Error('The server sent no grid.');
    return draft;
  }

  /** Unlisted grids (played only through their link), newest first. */
  async unlistedGrids(): Promise<AdminUnlistedGridDto[]> {
    return (await this.client.admin.unlisted.get()) ?? [];
  }

  /** Saves a previewed draft as a permanent special grid; its link is /g/{linkId}. */
  async createUnlistedGrid(draftId: string, name: string | null): Promise<AdminUnlistedGridDto> {
    const grid = await this.client.admin.unlisted.post({ draftId, name: name || null });
    if (!grid) throw new Error('The server sent no grid.');
    return grid;
  }

  /** Renames an unlisted grid; players see the name as its title. An empty name removes it. */
  async renameUnlistedGrid(gridId: string, name: string | null): Promise<void> {
    await this.client.admin.unlisted.byGridId(gridId).name.put({ name: name || null });
  }

  /** Turns off an unlisted grid's link. */
  async deleteUnlistedGrid(gridId: string): Promise<void> {
    await this.client.admin.unlisted.byGridId(gridId).delete();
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

  /** The Discord servers that set up the bot and its recent posts, filtered by name or ID. */
  async adminDiscord(q: string, failedOnly = false): Promise<AdminDiscordDto> {
    const overview = await this.client.admin.discordServers.get({
      queryParameters: { q: q || undefined, failedOnly: failedOnly || undefined },
    });
    if (!overview) throw new Error('The server sent no Discord overview.');
    return overview;
  }

  /** Sends a failed Discord post again, to the server's current channel. */
  async retryDiscordPost(id: string): Promise<void> {
    await this.client.admin.discordServers.posts.byId(id).retry.post();
  }

  /** Open and recently closed community votes on nerfing clues. */
  async votes(): Promise<NerfVotesDto> {
    const votes = await this.client.nerfVotes.get();
    if (!votes) throw new Error('The server sent no votes.');
    return votes;
  }

  /** Casts or changes the player's vote. Only players with an account can vote. */
  async castVote(id: string, level: NerfLevel): Promise<void> {
    await this.client.nerfVotes.byId(id).ballot.put({ level });
  }

  /** Clues the generator can pick whose label contains the query, with how many anime match them. */
  async adminNerfClues(q: string, max = 20): Promise<AdminNerfClueDto[]> {
    return (await this.client.admin.clueNerfs.clues.get({ queryParameters: { q: q || undefined, max } })) ?? [];
  }

  /** The active nerfs. */
  async adminNerfs(): Promise<AdminNerfDto[]> {
    return (await this.client.admin.clueNerfs.get()) ?? [];
  }

  /** Sets how much less often a clue shows up (1 to 100, 100 bans it); 0 removes the nerf. Returns every nerf. */
  async setNerf(identity: string, percentLess: number): Promise<AdminNerfDto[]> {
    return (await this.client.admin.clueNerfs.put({ identity, percentLess })) ?? [];
  }

  async deleteNerf(id: string): Promise<void> {
    await this.client.admin.clueNerfs.byId(id).delete();
  }

  /** Every vote with its turnout. The tally of a running vote is only included when revealed. */
  async adminVotes(revealRunning = false): Promise<NerfVoteDto[]> {
    return (await this.client.admin.clueVotes.get({ queryParameters: { revealRunning: revealRunning || undefined } })) ?? [];
  }

  /** Opens a vote on a clue. Returns every vote. */
  async openVote(identity: string, endsAt: Date | null, announce: boolean): Promise<NerfVoteDto[]> {
    return (await this.client.admin.clueVotes.post({ identity, endsAt, announce })) ?? [];
  }

  /** Closes a vote now and applies its result. Returns every vote. */
  async closeVote(id: string): Promise<NerfVoteDto[]> {
    return (await this.client.admin.clueVotes.byId(id).close.post()) ?? [];
  }

  async deleteVote(id: string): Promise<void> {
    await this.client.admin.clueVotes.byId(id).delete();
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

  async search(query: string, ref: GridRef = {}, max = 10): Promise<AnimeSearchResultDto[]> {
    return (
      (await this.client.anime.search.get({
        queryParameters: { q: query, max, date: toDateOnly(ref.date), unlisted: ref.unlisted },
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
