import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { App } from './app';
import { formatCountdown } from './core/clock';

describe('App', () => {
  it('renders the site title', async () => {
    TestBed.configureTestingModule({ imports: [App], providers: [provideRouter([])] });
    const fixture = TestBed.createComponent(App);
    await fixture.whenStable();
    expect((fixture.nativeElement as HTMLElement).querySelector('h1')?.textContent).toContain('Anime Grid');
  });
});

describe('formatCountdown', () => {
  it('formats hours, minutes and seconds', () => {
    expect(formatCountdown((3 * 3600 + 4 * 60 + 9) * 1000)).toBe('3h 04m 09s');
    expect(formatCountdown((4 * 60 + 9) * 1000)).toBe('4m 09s');
    expect(formatCountdown(0)).toBe('now');
  });
});
