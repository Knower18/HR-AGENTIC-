import { ChangeDetectionStrategy, Component, input, output } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { MatIconModule } from '@angular/material/icon';

/** Friendly error block with an optional Retry button. */
@Component({
  selector: 'app-error-state',
  imports: [MatButtonModule, MatIconModule],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <div class="error-state">
      <mat-icon>error_outline</mat-icon>
      <div class="text">
        <strong>{{ title() }}</strong>
        <span>{{ message() }}</span>
      </div>
      @if (showRetry()) {
        <button matButton="outlined" (click)="retry.emit()">
          <mat-icon>refresh</mat-icon>
          Retry
        </button>
      }
    </div>
  `,
  styles: `
    .error-state {
      display: flex;
      align-items: center;
      gap: 16px;
      padding: 20px;
      border-radius: 12px;
      border: 1px solid #f3c2c0;
      background: #fff5f5;
      color: #8c1d18;
      > mat-icon { font-size: 32px; width: 32px; height: 32px; }
    }
    .text { display: flex; flex-direction: column; gap: 2px; flex: 1; }
  `,
})
export class ErrorStateComponent {
  readonly title = input('Could not load data');
  readonly message = input('Something went wrong. Please try again.');
  readonly showRetry = input(true);
  readonly retry = output<void>();
}
