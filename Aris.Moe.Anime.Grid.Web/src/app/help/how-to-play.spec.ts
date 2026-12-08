import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { HowToPlay, HowToPlayDialog } from './how-to-play';

describe('HowToPlayDialog', () => {
  it('explains clues, mistakes, scoring and the daily grid', async () => {
    TestBed.configureTestingModule({ providers: [provideRouter([])] });
    const fixture = TestBed.createComponent(HowToPlayDialog);
    await fixture.whenStable();

    const el = fixture.nativeElement as HTMLElement;
    expect(el.querySelector('[role=dialog]')?.getAttribute('aria-labelledby')).toBe('how-title');
    const text = el.textContent ?? '';
    expect(text).toContain('fits both');
    expect(text).toContain('counts as a mistake');
    expect(text).toContain('0 to 100 points');
    expect(text).toContain('90+');
    expect(text).toContain('midnight UTC');
    expect([...el.querySelectorAll('a')].map((a) => a.getAttribute('href'))).toEqual(['/leaderboard', '/archive']);
  });

  it('closes with the button and with Escape', async () => {
    TestBed.configureTestingModule({ providers: [provideRouter([])] });
    const howToPlay = TestBed.inject(HowToPlay);
    howToPlay.show();
    const fixture = TestBed.createComponent(HowToPlayDialog);
    await fixture.whenStable();

    (fixture.nativeElement as HTMLElement).querySelector<HTMLButtonElement>('.primary')!.click();
    expect(howToPlay.open()).toBe(false);

    howToPlay.show();
    document.dispatchEvent(new KeyboardEvent('keydown', { key: 'Escape' }));
    expect(howToPlay.open()).toBe(false);
  });
});
