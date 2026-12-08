import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { DateOnly } from '@microsoft/kiota-abstractions';
import { SharedResultDto } from '../api/models';
import { ApiService } from '../core/api.service';
import { SharedResultPage } from './shared-result-page';

function shared(extra: Partial<SharedResultDto> = {}): SharedResultDto {
  return {
    date: new DateOnly({ year: 2026, month: 12, day: 8 }),
    playerName: 'Aris',
    size: 3,
    columns: [{ label: 'Studio: MAPPA' }, { label: 'Tag: Romance' }, { label: '2000s' }],
    rows: [{ label: 'Manga' }, { label: 'TV' }, { label: 'Movie' }],
    cells: Array.from({ length: 9 }, (_, index) =>
      index === 0 ? { index, score: 80, tier: 'Rare', anime: null } : { index, score: null, tier: null, anime: null },
    ),
    guessCount: 3,
    mistakeCount: 2,
    gaveUp: true,
    totalScore: 80,
    maxScore: 900,
    revealed: false,
    isMine: false,
    canPlay: true,
    isToday: true,
    ...extra,
  };
}

async function render(result: SharedResultDto) {
  const sharedResult = vi.fn().mockResolvedValue(result);
  TestBed.configureTestingModule({ providers: [provideRouter([]), { provide: ApiService, useValue: { sharedResult } }] });
  const fixture = TestBed.createComponent(SharedResultPage);
  fixture.componentRef.setInput('id', 'abcdefghijklmnopqrstuv');
  await fixture.whenStable();
  return { el: fixture.nativeElement as HTMLElement, sharedResult };
}

describe('SharedResultPage', () => {
  it('shows who played, the score and the rarity of each cell, and invites the viewer to play', async () => {
    const { el, sharedResult } = await render(shared());

    expect(sharedResult).toHaveBeenCalledWith('abcdefghijklmnopqrstuv');
    expect(el.querySelector('h2')?.textContent).toBe('Aris played Anime Grid 2026-12-08');
    expect(el.textContent).toContain('2 mistakes');
    const cells = [...el.querySelectorAll('td.cell')];
    expect(cells.length).toBe(9);
    expect(cells[0].className).toContain('Rare');
    expect(cells[0].textContent?.trim()).toBe('80');
    expect(cells[1].className).toContain('empty');
    expect(el.querySelector('img')).toBeNull();
    expect(el.querySelector('a.button')?.textContent?.trim()).toBe("Play today's grid");
  });

  it('shows the anime to a viewer who finished that day', async () => {
    const cells = shared().cells!;
    cells[0] = { ...cells[0], anime: { id: 1, title: 'Frieren', coverUrl: 'https://example.com/c.jpg' } };
    const { el } = await render(shared({ cells, revealed: true, canPlay: false }));

    expect(el.querySelector('td.cell')?.textContent).toContain('Frieren');
    expect(el.querySelector('td.cell img')).not.toBeNull();
  });

  it('says when the link leads nowhere', async () => {
    const sharedResult = vi.fn().mockRejectedValue(new Error('There is no shared result at this link.'));
    TestBed.configureTestingModule({ providers: [provideRouter([]), { provide: ApiService, useValue: { sharedResult } }] });
    const fixture = TestBed.createComponent(SharedResultPage);
    fixture.componentRef.setInput('id', 'nope');
    await fixture.whenStable();

    expect((fixture.nativeElement as HTMLElement).querySelector('[role=alert]')).not.toBeNull();
  });
});
