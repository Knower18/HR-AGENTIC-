import { ChangeDetectionStrategy, Component, input } from '@angular/core';
import { MatProgressSpinnerModule } from '@angular/material/progress-spinner';

/** Centered spinner with optional caption. Used as the loading state of every list / page. */
@Component({
  selector: 'app-loading-overlay',
  imports: [MatProgressSpinnerModule],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="overlay" [class.inline]="inline()">
      <mat-progress-spinner mode="indeterminate" [diameter]="inline() ? 28 : 40" />
      @if (message()) {
        <span class="muted">{{ message() }}</span>
      }
    </div>
  `,
  styles: `
    .overlay {
      display: flex;
      flex-direction: column;
      align-items: center;
      justify-content: center;
      gap: 12px;
      padding: 48px 16px;
      min-height: 160px;
    }
    .overlay.inline { padding: 16px; min-height: 0; flex-direction: row; }
  `,
})
export class LoadingOverlayComponent {
  readonly message = input<string>('Loading…');
  readonly inline = input(false);
}
