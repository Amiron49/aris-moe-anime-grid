import { TestBed } from '@angular/core/testing';
import { CellDto } from '../api/models';
import { CellComponent } from './cell';

async function render(cell: CellDto, locked = false) {
  const fixture = TestBed.createComponent(CellComponent);
  fixture.componentRef.setInput('cell', cell);
  fixture.componentRef.setInput('locked', locked);
  await fixture.whenStable();
  return fixture;
}

describe('CellComponent', () => {
  it('shows an empty cell as a button that emits its index', async () => {
    const fixture = await render({ index: 4, anime: null, isPlaceholder: false });
    const picked: number[] = [];
    fixture.componentInstance.pick.subscribe((i) => picked.push(i));

    const button = fixture.nativeElement.querySelector('[data-state="empty"]') as HTMLButtonElement;
    button.click();

    expect(picked).toEqual([4]);
  });

  it('treats an empty anime object as an empty cell', async () => {
    const fixture = await render({ index: 3, anime: {}, isPlaceholder: false });
    expect(fixture.nativeElement.querySelector('[data-state="empty"]')).not.toBeNull();
  });

  it('disables empty cells once the round is over', async () => {
    const fixture = await render({ index: 0, anime: null, isPlaceholder: false }, true);
    const button = fixture.nativeElement.querySelector('[data-state="empty"]') as HTMLButtonElement;
    expect(button.disabled).toBe(true);
  });

  it('shows a filled cell with title and tier', async () => {
    const fixture = await render({
      index: 1,
      anime: { id: 1, title: 'Frieren', coverUrl: 'https://example.com/c.jpg' },
      score: 72,
      tier: 'Rare',
      isPlaceholder: false,
    });
    const filled = fixture.nativeElement.querySelector('[data-state="filled"]') as HTMLElement;

    expect(filled.textContent).toContain('Frieren');
    expect(filled.textContent).toContain('🟥 Rare · 72');
    expect(filled.querySelector('img')?.getAttribute('src')).toBe('https://example.com/c.jpg');
  });

  it('shows a placeholder for anime that no longer exist', async () => {
    const fixture = await render({ index: 2, anime: null, isPlaceholder: true, score: 0 });
    expect(fixture.nativeElement.querySelector('[data-state="placeholder"]')).not.toBeNull();
    expect(fixture.nativeElement.querySelector('button')).toBeNull();
  });

  it('marks a wrong guess with the flash class', async () => {
    const fixture = await render({ index: 0, anime: null, isPlaceholder: false });
    fixture.componentRef.setInput('flash', true);
    await fixture.whenStable();
    expect(fixture.nativeElement.querySelector('.flash')).not.toBeNull();
  });
});
