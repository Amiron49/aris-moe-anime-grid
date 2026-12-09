import { NavigationError } from '@angular/router';

/** sessionStorage key holding when we last reloaded because of a missing chunk. */
export const STALE_CHUNK_RELOAD_KEY = 'stale-chunk-reload-at';

/** A second reload within this window means the reload did not help, so we stop instead of looping. */
const RELOAD_GUARD_MS = 10_000;

/**
 * True when a lazy-loaded chunk could not be fetched. After a deploy, a tab opened earlier still asks for the old
 * hashed chunk files, which the new image no longer has (404). Each browser words the error differently.
 */
export function isChunkLoadError(error: unknown): boolean {
  const message = error instanceof Error ? `${error.name}: ${error.message}` : String(error);
  return /Failed to fetch dynamically imported module|error loading dynamically imported module|Importing a module script failed|ChunkLoadError|Loading chunk [\w-]+ failed/i.test(
    message,
  );
}

/**
 * Router navigation error handler: when a page's chunk is missing because a new version was deployed, load the
 * target URL fresh from the server, which serves the new index.html and its new chunks.
 */
export function reloadOnStaleChunk(
  event: NavigationError,
  storage: Pick<Storage, 'getItem' | 'setItem'> | undefined = safeSessionStorage(),
  navigate: (url: string) => void = (url) => window.location.assign(url),
  now: () => number = Date.now,
): void {
  if (!isChunkLoadError(event.error)) return;

  const last = Number(storage?.getItem(STALE_CHUNK_RELOAD_KEY) ?? 0);
  if (now() - last < RELOAD_GUARD_MS) {
    console.error('A page chunk is still missing after reloading; not reloading again.', event.error);
    return;
  }
  storage?.setItem(STALE_CHUNK_RELOAD_KEY, String(now()));
  navigate(event.url);
}

function safeSessionStorage(): Storage | undefined {
  try {
    return window.sessionStorage;
  } catch {
    return undefined; // Blocked storage: still reload, just without the loop guard surviving the reload.
  }
}
