import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { Theme, ThemeService } from './theme';

/** Auto / Light / Dark. */
@Component({
  selector: 'app-theme-switch',
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <span class="label" id="theme-label">Theme</span>
    <span class="options" role="group" aria-labelledby="theme-label">
      @for (option of options; track option.value) {
        <button type="button" [attr.aria-pressed]="theme() === option.value" (click)="pick(option.value)">
          {{ option.label }}
        </button>
      }
    </span>
  `,
  styles: `
    :host { display: inline-flex; align-items: center; gap: 0.4rem; }
    .options { display: inline-flex; }
    button { font: inherit; font-size: 0.85rem; min-height: 2rem; padding: 0 0.6rem; border: 1px solid var(--fg);
      background: var(--bg); color: var(--fg); cursor: pointer; }
    button + button { border-left: 0; }
    button[aria-pressed='true'] { background: var(--fg); color: var(--bg); }
  `,
})
export class ThemeSwitch {
  private readonly themes = inject(ThemeService);
  protected readonly theme = this.themes.theme;
  protected readonly options: { value: Theme; label: string }[] = [
    { value: 'auto', label: 'Auto' },
    { value: 'light', label: 'Light' },
    { value: 'dark', label: 'Dark' },
  ];

  protected pick(theme: Theme): void {
    this.themes.set(theme);
  }
}
