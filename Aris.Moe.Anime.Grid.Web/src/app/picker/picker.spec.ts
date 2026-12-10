import { TestBed } from '@angular/core/testing';
import { AnimeSearchResultDto } from '../api/models';
import { ApiService } from '../core/api.service';
import { PickerComponent, searchDebounceMs } from './picker';

const wait = (ms: number) => new Promise((resolve) => setTimeout(resolve, ms));

const results: AnimeSearchResultDto[] = [
  { id: 1, title: 'Cowboy Bebop', coverUrl: null, year: 1998 },
  { id: 2, title: 'Cowboy Bebop: The Movie', coverUrl: null, year: null },
];

describe('PickerComponent', () => {
  let search: ReturnType<typeof vi.fn>;

  beforeEach(() => {
    search = vi.fn().mockResolvedValue(results);
    TestBed.configureTestingModule({ providers: [{ provide: ApiService, useValue: { search } }] });
  });

  async function render() {
    const fixture = TestBed.createComponent(PickerComponent);
    fixture.componentRef.setInput('column', { label: 'TV series', description: '' });
    fixture.componentRef.setInput('row', { label: 'Studio: Sunrise', description: '' });
    fixture.componentRef.setInput('date', '2026-12-08');
    await fixture.whenStable();
    return fixture;
  }

  async function type(fixture: Awaited<ReturnType<typeof render>>, text: string) {
    const input = fixture.nativeElement.querySelector('input') as HTMLInputElement;
    input.value = text;
    input.dispatchEvent(new Event('input'));
    await wait(searchDebounceMs + 30);
    await fixture.whenStable();
    return input;
  }

  function key(input: HTMLInputElement, key: string) {
    input.dispatchEvent(new KeyboardEvent('keydown', { key, bubbles: true }));
  }

  it('shows both labels of the cell', async () => {
    const fixture = await render();
    const title = fixture.nativeElement.querySelector('h2').textContent;
    expect(title).toContain('TV series');
    expect(title).toContain('Studio: Sunrise');
  });

  it('waits for 2 characters and debounces the search', async () => {
    const fixture = await render();
    await type(fixture, 'c');
    expect(search).not.toHaveBeenCalled();

    const input = fixture.nativeElement.querySelector('input') as HTMLInputElement;
    input.value = 'co';
    input.dispatchEvent(new Event('input'));
    input.value = 'cow';
    input.dispatchEvent(new Event('input'));
    await wait(searchDebounceMs - 100);
    expect(search).not.toHaveBeenCalled();
    await wait(130);
    expect(search).toHaveBeenCalledTimes(1);
    expect(search).toHaveBeenCalledWith('cow', { date: '2026-12-08', unlisted: undefined });
  });

  it('lists results and hides a missing year', async () => {
    const fixture = await render();
    await type(fixture, 'cowboy');
    const items = fixture.nativeElement.querySelectorAll('li[role="option"]');

    expect(items.length).toBe(2);
    expect(items[0].textContent).toContain('1998');
    expect(items[1].querySelector('.year')).toBeNull();
  });

  it('moves with the arrow keys and picks with Enter', async () => {
    const fixture = await render();
    const picked: AnimeSearchResultDto[] = [];
    fixture.componentInstance.picked.subscribe((a) => picked.push(a));
    const input = await type(fixture, 'cowboy');

    key(input, 'ArrowDown');
    key(input, 'Enter');

    expect(picked.map((a) => a.id)).toEqual([2]);
  });

  it('closes on Escape', async () => {
    const fixture = await render();
    let closed = 0;
    fixture.componentInstance.close.subscribe(() => closed++);

    document.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape' }));

    expect(closed).toBe(1);
  });

  it('shows the error of a wrong guess and clears the selection', async () => {
    const fixture = await render();
    await type(fixture, 'cowboy');

    fixture.componentRef.setInput('error', "Cowboy Bebop doesn't match Studio: Sunrise.");
    fixture.componentInstance.clearSelection();
    await fixture.whenStable();

    expect(fixture.nativeElement.querySelector('[role="alert"]').textContent).toContain("doesn't match");
    expect(fixture.nativeElement.querySelector('li.active')).toBeNull();
  });

  it('shows how many anime fit the cell, before and while searching', async () => {
    const fixture = await render();
    fixture.componentRef.setInput('possible', 142);
    await fixture.whenStable();
    const count = () => (fixture.nativeElement.querySelector('.possible') as HTMLElement | null)?.textContent?.trim();
    expect(count()).toBe('142 possible anime fit this cell');

    await type(fixture, 'gundam');
    expect(count()).toBe('142 possible anime fit this cell');

    fixture.componentRef.setInput('possible', 1);
    await fixture.whenStable();
    expect(count()).toBe('1 possible anime fits this cell');
  });

  it('says so when a search is rate limited, instead of "no anime found"', async () => {
    search.mockRejectedValueOnce({ responseStatusCode: 429 });
    const fixture = await render();
    await type(fixture, 'cowboy');
    const text = fixture.nativeElement.querySelector('ul').textContent;
    expect(text).toContain('Too many requests');
    expect(text).not.toContain('No anime found');

    await type(fixture, 'cowboy b');
    expect(fixture.nativeElement.querySelector('ul').textContent).not.toContain('Too many requests');
  });

  it('leaves the count out when the server sent none', async () => {
    const fixture = await render();
    expect(fixture.nativeElement.querySelector('.possible')).toBeNull();
  });
});
