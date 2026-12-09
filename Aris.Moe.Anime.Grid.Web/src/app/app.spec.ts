import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { App } from './app';
import { ApiService } from './core/api.service';
import { formatCountdown } from './core/clock';

describe('App', () => {
  it('renders the site title', async () => {
    TestBed.configureTestingModule({ imports: [App], providers: [provideRouter([])] });
    const fixture = TestBed.createComponent(App);
    await fixture.whenStable();
    expect((fixture.nativeElement as HTMLElement).querySelector('h1')?.textContent).toContain('Anime Grid');
  });

  it('keeps Today beside the title and opens the other links from the menu button', async () => {
    TestBed.configureTestingModule({ imports: [App], providers: [provideRouter([])] });
    const fixture = TestBed.createComponent(App);
    await fixture.whenStable();
    const el = fixture.nativeElement as HTMLElement;
    expect(el.querySelector('header.site > a.today')?.textContent?.trim()).toBe('Today');

    const toggle = el.querySelector('.menu-toggle') as HTMLButtonElement;
    const menu = el.querySelector('#site-menu') as HTMLElement;
    expect(toggle.getAttribute('aria-expanded')).toBe('false');
    toggle.click();
    await fixture.whenStable();
    expect(toggle.getAttribute('aria-expanded')).toBe('true');
    expect(menu.classList).toContain('open');

    document.body.click();
    await fixture.whenStable();
    expect(menu.classList).not.toContain('open');
  });

  it('shows a signed-in player as a wrench icon, with the name for screen readers and the tooltip', async () => {
    const api = { account: vi.fn().mockResolvedValue({ signedIn: true, displayName: 'A very long display name indeed' }) };
    TestBed.configureTestingModule({ imports: [App], providers: [provideRouter([]), { provide: ApiService, useValue: api }] });
    const fixture = TestBed.createComponent(App);
    await fixture.whenStable();
    const link = (fixture.nativeElement as HTMLElement).querySelector('nav a.account') as HTMLAnchorElement;
    expect(link.querySelector('.icon')?.textContent).toBe('🔧');
    expect(link.querySelector('.name')?.textContent).toBe('A very long display name indeed');
    expect(link.title).toBe('A very long display name indeed');
  });

  it('opens How to play from the footer', async () => {
    TestBed.configureTestingModule({ imports: [App], providers: [provideRouter([])] });
    const fixture = TestBed.createComponent(App);
    await fixture.whenStable();
    const el = fixture.nativeElement as HTMLElement;
    (el.querySelector('footer .link') as HTMLButtonElement).click();
    await fixture.whenStable();
    expect(el.querySelector('app-how-to-play')).not.toBeNull();
  });

  it('shows the running version in the footer', async () => {
    const api = { account: vi.fn().mockResolvedValue({ signedIn: false }), version: vi.fn().mockResolvedValue('2026.12.08.3') };
    TestBed.configureTestingModule({ imports: [App], providers: [provideRouter([]), { provide: ApiService, useValue: api }] });
    const fixture = TestBed.createComponent(App);
    await fixture.whenStable();
    expect((fixture.nativeElement as HTMLElement).querySelector('footer .version')?.textContent).toBe('v2026.12.08.3');
  });
});

describe('formatCountdown', () => {
  it('formats hours, minutes and seconds', () => {
    expect(formatCountdown((3 * 3600 + 4 * 60 + 9) * 1000)).toBe('3h 04m 09s');
    expect(formatCountdown((4 * 60 + 9) * 1000)).toBe('4m 09s');
    expect(formatCountdown(0)).toBe('now');
  });
});
