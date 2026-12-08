import { TestBed } from '@angular/core/testing';
import { ThemeSwitch } from './theme-switch';
import { ThemeService, readTheme } from './theme';

function clearCookie() {
  document.cookie = 'theme=; Path=/; Max-Age=0';
  document.documentElement.removeAttribute('data-theme');
}

describe('theme', () => {
  beforeEach(clearCookie);
  afterEach(clearCookie);

  it('reads Light or Dark from the cookie and Auto otherwise', () => {
    expect(readTheme('')).toBe('auto');
    expect(readTheme('a=1; theme=dark')).toBe('dark');
    expect(readTheme('theme=light; b=2')).toBe('light');
    expect(readTheme('theme=purple')).toBe('auto');
  });

  it('keeps a picked theme in a cookie and removes it for Auto', () => {
    const themes = TestBed.inject(ThemeService);

    themes.set('dark');
    expect(document.documentElement.getAttribute('data-theme')).toBe('dark');
    expect(document.cookie).toContain('theme=dark');

    themes.set('auto');
    expect(document.documentElement.hasAttribute('data-theme')).toBe(false);
    expect(document.cookie).not.toContain('theme=');
  });

  it('offers Auto, Light and Dark with Auto picked by default', async () => {
    const fixture = TestBed.createComponent(ThemeSwitch);
    await fixture.whenStable();
    const el = fixture.nativeElement as HTMLElement;
    const buttons = [...el.querySelectorAll('button')];
    expect(buttons.map((b) => b.textContent?.trim())).toEqual(['Auto', 'Light', 'Dark']);
    expect(buttons.map((b) => b.getAttribute('aria-pressed'))).toEqual(['true', 'false', 'false']);

    buttons[2].click();
    await fixture.whenStable();
    expect(buttons.map((b) => b.getAttribute('aria-pressed'))).toEqual(['false', 'false', 'true']);
    expect(readTheme()).toBe('dark');
  });
});
