import { Injectable, effect, inject, signal } from '@angular/core';
import { TitleLanguage, TitleLanguageObject } from '../api/models';
import { AccountStore } from './account.store';
import { ApiService } from './api.service';

export type { TitleLanguage };

/** Anything with the three titles the server sends: search results, cells, reveal examples. */
export interface Titled {
  title?: string | null;
  englishTitle?: string | null;
  japaneseTitle?: string | null;
}

export const titleLanguages: readonly { value: TitleLanguage; label: string; example: string }[] = [
  { value: TitleLanguageObject.Romaji, label: 'Romaji', example: 'Shingeki no Kyojin' },
  { value: TitleLanguageObject.English, label: 'English', example: 'Attack on Titan' },
  { value: TitleLanguageObject.Japanese, label: 'Japanese', example: '進撃の巨人' },
];

const storageKey = 'titleLanguage';

/** The title to show in the given language, falling back to the main (romaji) title when it's missing. */
export function displayTitle(anime: Titled, language: TitleLanguage): string {
  const main = anime.title ?? '';
  switch (language) {
    case TitleLanguageObject.English:
      return anime.englishTitle || main;
    case TitleLanguageObject.Japanese:
      return anime.japaneseTitle || main;
    default:
      return main;
  }
}

/**
 * The main title when it differs from what is shown, so title clues (judged on the main title) stay readable.
 * Null when the shown title already is the main title.
 */
export function mainTitleIfDifferent(anime: Titled, language: TitleLanguage): string | null {
  const main = anime.title ?? '';
  return displayTitle(anime, language) === main ? null : main;
}

function isTitleLanguage(value: unknown): value is TitleLanguage {
  return titleLanguages.some((l) => l.value === value);
}

function readStored(): TitleLanguage {
  try {
    const stored = globalThis.localStorage?.getItem(storageKey);
    return isTitleLanguage(stored) ? stored : TitleLanguageObject.Romaji;
  } catch {
    return TitleLanguageObject.Romaji;
  }
}

function store(language: TitleLanguage): void {
  try {
    if (language === TitleLanguageObject.Romaji) globalThis.localStorage?.removeItem(storageKey);
    else globalThis.localStorage?.setItem(storageKey, language);
  } catch {
    // Private mode or storage off: the server still has it.
  }
}

/**
 * Which anime titles the player wants to see. The server keeps it per player (anonymous ones too); a copy in local
 * storage shows the right titles before the account has loaded.
 */
@Injectable({ providedIn: 'root' })
export class TitleService {
  private readonly api = inject(ApiService);
  private readonly accounts = inject(AccountStore);

  readonly language = signal<TitleLanguage>(readStored());

  constructor() {
    // Whatever the server says wins once the account is in: another device may have changed it, or a sign-in or
    // sign-out switched to another player.
    effect(() => {
      const fromServer = this.accounts.account()?.titleLanguage;
      if (isTitleLanguage(fromServer)) {
        this.language.set(fromServer);
        store(fromServer);
      }
    });
  }

  display(anime: Titled): string {
    return displayTitle(anime, this.language());
  }

  /** The lang attribute for the shown title, so screen readers and fonts treat Japanese as Japanese. */
  lang(anime: Titled): string | null {
    return this.language() === TitleLanguageObject.Japanese && anime.japaneseTitle ? 'ja' : null;
  }

  /** The main title under a shown English or Japanese one, so title clues can still be checked. */
  mainIfDifferent(anime: Titled): string | null {
    return mainTitleIfDifferent(anime, this.language());
  }

  /** Switches right away and saves on the server. Throws if the server refused; the old choice is back then. */
  async set(language: TitleLanguage): Promise<void> {
    const previous = this.language();
    this.language.set(language);
    store(language);
    try {
      this.accounts.set(await this.api.setTitleLanguage(language));
    } catch (e) {
      this.language.set(previous);
      store(previous);
      throw e;
    }
  }
}
