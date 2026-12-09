import { TestBed } from '@angular/core/testing';
import { CellComponent } from '../grid/cell';
import { AccountStore } from './account.store';
import { ApiService } from './api.service';
import { TitleService, displayTitle, mainTitleIfDifferent } from './titles';

const titan = { title: 'Shingeki no Kyojin', englishTitle: 'Attack on Titan', japaneseTitle: '進撃の巨人' };
const obscure = { title: 'Kakushigoto' };

describe('titles', () => {
  beforeEach(() => localStorage.removeItem('titleLanguage'));
  afterEach(() => localStorage.removeItem('titleLanguage'));

  it('shows the picked title and falls back to the main one', () => {
    expect(displayTitle(titan, 'Romaji')).toBe('Shingeki no Kyojin');
    expect(displayTitle(titan, 'English')).toBe('Attack on Titan');
    expect(displayTitle(titan, 'Japanese')).toBe('進撃の巨人');
    expect(displayTitle(obscure, 'English')).toBe('Kakushigoto');
    expect(displayTitle({ ...obscure, japaneseTitle: '' }, 'Japanese')).toBe('Kakushigoto');
  });

  it('names the main title only when something else is shown', () => {
    expect(mainTitleIfDifferent(titan, 'Romaji')).toBeNull();
    expect(mainTitleIfDifferent(titan, 'English')).toBe('Shingeki no Kyojin');
    expect(mainTitleIfDifferent(obscure, 'Japanese')).toBeNull();
  });

  it('starts from the copy on this device, then follows the server', () => {
    localStorage.setItem('titleLanguage', 'English');
    const titles = TestBed.inject(TitleService);
    expect(titles.language()).toBe('English');

    TestBed.inject(AccountStore).set({ signedIn: false, titleLanguage: 'Japanese' });
    TestBed.tick();
    expect(titles.language()).toBe('Japanese');
    expect(localStorage.getItem('titleLanguage')).toBe('Japanese');
  });

  it('saves a pick on the server and goes back if that fails', async () => {
    const api = TestBed.inject(ApiService);
    const titles = TestBed.inject(TitleService);
    const put = vi.spyOn(api, 'setTitleLanguage').mockResolvedValueOnce({ signedIn: false, titleLanguage: 'English' });

    await titles.set('English');
    expect(put).toHaveBeenCalledWith('English');
    expect(titles.language()).toBe('English');

    put.mockRejectedValueOnce(new Error('offline'));
    await expect(titles.set('Japanese')).rejects.toThrow('offline');
    expect(titles.language()).toBe('English');
  });

  it('shows the picked title in a grid cell', async () => {
    TestBed.inject(AccountStore).set({ signedIn: false, titleLanguage: 'Japanese' });
    const fixture = TestBed.createComponent(CellComponent);
    fixture.componentRef.setInput('cell', { index: 0, anime: { id: 1, ...titan }, score: 10, tier: 'Common', isPlaceholder: false });
    await fixture.whenStable();
    const title = (fixture.nativeElement as HTMLElement).querySelector('.title')!;
    expect(title.textContent?.trim()).toBe('進撃の巨人');
    expect(title.getAttribute('lang')).toBe('ja');
  });
});
