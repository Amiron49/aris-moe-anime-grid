import { NavigationError } from '@angular/router';
import { isChunkLoadError, reloadOnStaleChunk, STALE_CHUNK_RELOAD_KEY } from './stale-chunk';

function memoryStorage() {
  const values = new Map<string, string>();
  return { getItem: (k: string) => values.get(k) ?? null, setItem: (k: string, v: string) => void values.set(k, v) };
}

const chromeError = new TypeError('Failed to fetch dynamically imported module: https://anime-grid.aris.moe/chunk-ABC123.js');

describe('isChunkLoadError', () => {
  it('recognises the missing-chunk errors of Chrome, Firefox and Safari', () => {
    expect(isChunkLoadError(chromeError)).toBe(true);
    expect(isChunkLoadError(new TypeError('error loading dynamically imported module: https://x/chunk-A.js'))).toBe(true);
    expect(isChunkLoadError(new TypeError('Importing a module script failed.'))).toBe(true);
  });

  it('ignores other errors', () => {
    expect(isChunkLoadError(new Error('Cannot read properties of undefined'))).toBe(false);
    expect(isChunkLoadError(undefined)).toBe(false);
  });
});

describe('reloadOnStaleChunk', () => {
  it('loads the target page fresh when its chunk is missing', () => {
    const navigate = vi.fn();
    reloadOnStaleChunk(new NavigationError(1, '/stats', chromeError), memoryStorage(), navigate, () => 100_000);
    expect(navigate).toHaveBeenCalledWith('/stats');
  });

  it('does not reload again right after a reload, so a broken deploy cannot loop', () => {
    const storage = memoryStorage();
    storage.setItem(STALE_CHUNK_RELOAD_KEY, String(95_000));
    const navigate = vi.fn();
    reloadOnStaleChunk(new NavigationError(1, '/stats', chromeError), storage, navigate, () => 100_000);
    expect(navigate).not.toHaveBeenCalled();
  });

  it('leaves other navigation errors alone', () => {
    const navigate = vi.fn();
    reloadOnStaleChunk(new NavigationError(1, '/stats', new Error('boom')), memoryStorage(), navigate, () => 100_000);
    expect(navigate).not.toHaveBeenCalled();
  });
});
