import { ChangeDetectionStrategy, Component, computed, input } from '@angular/core';
import { MatProgressSpinnerModule } from '@angular/material/progress-spinner';

type Tone = 'green' | 'amber' | 'red' | 'grey' | 'blue' | 'purple';

const TONES: Record<string, Tone> = {
  // Leave / document / employment statuses
  Pending: 'amber',
  Processing: 'blue',
  Approved: 'green',
  Ready: 'green',
  Active: 'green',
  Confirmed: 'green',
  Rejected: 'red',
  Failed: 'red',
  Terminated: 'red',
  Cancelled: 'grey',
  Expired: 'grey',
  OnLeave: 'amber',
  // Confidentiality
  Public: 'green',
  Internal: 'blue',
  Confidential: 'red',
  // Roles
  Admin: 'purple',
  HrManager: 'blue',
  Employee: 'grey',
  // Leave types
  Annual: 'blue',
  Sick: 'amber',
  Unpaid: 'grey',
};

const LABELS: Record<string, string> = {
  OnLeave: 'On leave',
  HrManager: 'HR Manager',
};

/**
 * Small coloured status pill. Colour is derived from the value, so every table in the app
 * renders statuses consistently (Pending = amber, Approved = green, Rejected = red, Cancelled = grey).
 */
@Component({
  selector: 'app-status-chip',
  imports: [MatProgressSpinnerModule],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <span class="chip tone-{{ tone() }}" [title]="hint() ?? ''">
      @if (spinner()) {
        <mat-progress-spinner mode="indeterminate" diameter="12" strokeWidth="2" />
      }
      {{ label() }}
    </span>
  `,
  styles: `
    :host {
      display: inline-flex;
    }
    .chip {
      display: inline-flex;
      align-items: center;
      gap: 6px;
      padding: 2px 10px;
      border-radius: 999px;
      font-size: 12px;
      font-weight: 500;
      line-height: 20px;
      white-space: nowrap;
      letter-spacing: 0.2px;
    }
    .tone-green { background: #e3f5e8; color: #14652f; }
    .tone-amber { background: #fff2d6; color: #8a5300; }
    .tone-red { background: #fde4e4; color: #9a231c; }
    .tone-grey { background: #eceff3; color: #4b5563; }
    .tone-blue { background: #e0ecff; color: #1a4f9c; }
    .tone-purple { background: #ece4ff; color: #4e2fa3; }
    mat-progress-spinner {
      --mdc-circular-progress-active-indicator-color: currentColor;
    }
  `,
})
export class StatusChipComponent {
  readonly value = input.required<string>();
  readonly spinner = input(false);
  readonly hint = input<string | null>(null);

  readonly tone = computed<Tone>(() => TONES[this.value()] ?? 'grey');
  readonly label = computed(() => LABELS[this.value()] ?? this.value());
}
