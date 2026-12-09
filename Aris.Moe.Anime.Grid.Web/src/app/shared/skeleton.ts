import { ChangeDetectionStrategy, Component, Directive, input } from '@angular/core';

/**
 * A grey placeholder with a moving glare, standing in for content that is still loading. The look lives in the global
 * `.skeleton` class (styles.css), so plain elements can use it too.
 *
 * - `text` (default): one line of text; set `width` to vary line lengths.
 * - `block`: a box, for buttons, inputs, cells and charts; give it a `height`.
 * - `circle`: a round dot, e.g. for the help buttons.
 * - `image`: a cover picture, 32×44 unless sized.
 */
@Component({
  selector: 'app-skeleton',
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: '',
  host: {
    class: 'skeleton',
    'aria-hidden': 'true',
    '[class.skeleton-text]': "shape() === 'text'",
    '[class.skeleton-block]': "shape() === 'block'",
    '[class.skeleton-circle]': "shape() === 'circle'",
    '[class.skeleton-image]': "shape() === 'image'",
    '[style.width]': 'width()',
    '[style.height]': 'height()',
  },
})
export class Skeleton {
  readonly shape = input<'text' | 'block' | 'circle' | 'image'>('text');
  /** Any CSS length; defaults depend on the shape. */
  readonly width = input<string | null>(null);
  readonly height = input<string | null>(null);
}

/**
 * Wraps the stand-in for a page or section while its data loads: screen readers hear `label` once, and the dummy
 * content inside can't be clicked, focused or read out (it is `inert`).
 */
@Component({
  selector: 'app-skeleton-region',
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <span class="visually-hidden" role="status">{{ label() }}</span>
    <div class="dummy" inert aria-hidden="true"><ng-content /></div>
  `,
  styles: `
    :host { display: block; }
    .dummy { pointer-events: none; user-select: none; }
  `,
  host: { 'aria-busy': 'true', 'data-loading': '' },
})
export class SkeletonRegion {
  readonly label = input('Loading…');
}

/**
 * For real content that is being reloaded or isn't ready for input yet: while `appLoading` is true it can't be
 * clicked or focused, is marked busy, and gets a glare sweeping over it.
 */
@Directive({
  selector: '[appLoading]',
  host: {
    '[attr.aria-busy]': "appLoading() ? 'true' : null",
    '[attr.inert]': "appLoading() ? '' : null",
    '[class.is-loading]': 'appLoading()',
  },
})
export class Loading {
  readonly appLoading = input(false);
}
