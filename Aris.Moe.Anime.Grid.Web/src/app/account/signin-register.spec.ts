import { Type } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { ApiService } from '../core/api.service';
import { RegisterPage } from './register-page';
import { SignInPage } from './signin-page';

// Pretend the browser supports passkeys, so the passkey option shows.
beforeEach(() => {
  vi.stubGlobal('PublicKeyCredential', function PublicKeyCredential() {});
  Object.defineProperty(navigator, 'credentials', { value: {}, configurable: true });
});
afterEach(() => vi.unstubAllGlobals());

const anonymous = { signedIn: false, passkeys: [], logins: [], providers: ['AniList', 'MyAnimeList'] };

function setup<T>(component: Type<T>) {
  const account = vi.fn().mockResolvedValue(anonymous);
  TestBed.configureTestingModule({ providers: [provideRouter([]), { provide: ApiService, useValue: { account } }] });
  return TestBed.createComponent(component);
}

/** The page's controls in order, as their visible text. */
const controls = (el: HTMLElement) =>
  [...el.querySelectorAll('button, .or, a.provider')].map((c) => c.textContent?.replace(/\s+/g, ' ').trim());

describe('SignInPage', () => {
  it('offers the passkey first, then "or" and the logins with their logos', async () => {
    const fixture = setup(SignInPage);
    await fixture.whenStable();

    const el = fixture.nativeElement as HTMLElement;
    expect(controls(el)).toEqual(['Sign in with a passkey', 'or', 'Sign in with AniList', 'Sign in with MyAnimeList']);
    const providers = [...el.querySelectorAll('a.provider')];
    expect(providers.map((a) => a.getAttribute('href'))).toEqual([
      '/auth/external/AniList',
      '/auth/external/MyAnimeList',
    ]);
    expect(providers.every((a) => a.querySelector('svg path'))).toBe(true);
  });

  it('sends the logins back to a return URL on this site, and ignores others', async () => {
    const fixture = setup(SignInPage);
    fixture.componentRef.setInput('returnUrl', '/link/discord?token=a%2Fb');
    await fixture.whenStable();
    const el = fixture.nativeElement as HTMLElement;
    expect(el.querySelector('a.provider')?.getAttribute('href')).toBe(
      '/auth/external/AniList?returnUrl=%2Flink%2Fdiscord%3Ftoken%3Da%252Fb',
    );

    for (const evil of ['https://evil.example/', '//evil.example/', '/\\evil.example/', '/\t/evil.example/']) {
      fixture.componentRef.setInput('returnUrl', evil);
      await fixture.whenStable();
      expect(el.querySelector('a.provider')?.getAttribute('href')).toBe('/auth/external/AniList');
    }
  });

  it('links to registration', async () => {
    const fixture = setup(SignInPage);
    await fixture.whenStable();

    const register = [...(fixture.nativeElement as HTMLElement).querySelectorAll('a')].find(
      (a) => a.getAttribute('href') === '/register',
    );
    expect(register?.textContent).toBe('Register');
  });
});

describe('RegisterPage', () => {
  it('offers a passkey account, then "or" and the logins, and links back to sign in only', async () => {
    const fixture = setup(RegisterPage);
    await fixture.whenStable();

    const el = fixture.nativeElement as HTMLElement;
    expect(controls(el)).toEqual(['Create with a passkey', 'or', 'Sign up with AniList', 'Sign up with MyAnimeList']);
    const links = [...el.querySelectorAll('a')].map((a) => a.getAttribute('href'));
    expect(links).toContain('/signin');
    expect(links).not.toContain('/register');
  });
});

describe('LoginOptions', () => {
  it('explains the MyAnimeList consent screen', async () => {
    const fixture = setup(SignInPage);
    await fixture.whenStable();
    expect((fixture.nativeElement as HTMLElement).textContent).toContain('only reads your user ID and name');
  });
});
