import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, inject } from '@angular/core';
import { FormControl, ReactiveFormsModule, Validators } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MAT_DIALOG_DATA, MatDialogModule, MatDialogRef } from '@angular/material/dialog';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatIconModule } from '@angular/material/icon';
import { MatInputModule } from '@angular/material/input';
import { LeaveRequestDto, ReviewLeaveRequest } from '../../core/models';
import { StatusChipComponent } from '../../shared';

export interface ReviewDialogData {
  request: LeaveRequestDto;
  decision: 'approve' | 'reject';
}

export type ReviewDialogResult = ReviewLeaveRequest;

/** Approve / reject confirmation with an optional reviewer comment. */
@Component({
  selector: 'app-review-dialog',
  imports: [
    DatePipe,
    ReactiveFormsModule,
    MatDialogModule,
    MatFormFieldModule,
    MatInputModule,
    MatButtonModule,
    MatIconModule,
    StatusChipComponent,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  template: `
    <h2 mat-dialog-title class="title">
      <mat-icon [class.approve]="isApprove" [class.reject]="!isApprove">{{ isApprove ? 'check_circle' : 'cancel' }}</mat-icon>
      {{ isApprove ? 'Approve' : 'Reject' }} leave request
    </h2>
    <mat-dialog-content>
      <div class="summary">
        <div class="row"><span class="muted">Employee</span><span>{{ data.request.employeeName }} <span class="muted">({{ data.request.employeeCode }})</span></span></div>
        <div class="row"><span class="muted">Type</span><app-status-chip [value]="data.request.leaveType" /></div>
        <div class="row"><span class="muted">Dates</span><span>{{ data.request.startDate | date: 'MMM d' }} – {{ data.request.endDate | date: 'MMM d, y' }} · {{ data.request.daysRequested }} day{{ data.request.daysRequested === 1 ? '' : 's' }}</span></div>
        @if (data.request.reason) {
          <div class="row"><span class="muted">Reason</span><span>{{ data.request.reason }}</span></div>
        }
      </div>
      <mat-form-field class="full-width">
        <mat-label>Comment (optional)</mat-label>
        <textarea matInput [formControl]="comment" rows="3" [placeholder]="isApprove ? 'e.g. Enjoy your holiday' : 'e.g. Team coverage is not available on those dates'"></textarea>
        <mat-hint align="end">{{ comment.value.length }}/500</mat-hint>
      </mat-form-field>
    </mat-dialog-content>
    <mat-dialog-actions align="end">
      <button matButton mat-dialog-close>Back</button>
      <button matButton="filled" [class.reject-btn]="!isApprove" (click)="submit()" [disabled]="comment.invalid" cdkFocusInitial>
        {{ isApprove ? 'Approve' : 'Reject' }}
      </button>
    </mat-dialog-actions>
  `,
  styles: `
    .title { display: flex; align-items: center; gap: 8px; }
    .approve { color: #1b7f3b; }
    .reject { color: var(--mat-sys-error); }
    .summary {
      display: flex; flex-direction: column; gap: 8px;
      padding: 12px 16px; margin: 4px 0 16px;
      background: var(--mat-sys-surface-container-low); border-radius: 10px;
      min-width: min(440px, 85vw);
    }
    .row { display: grid; grid-template-columns: 90px 1fr; gap: 8px; align-items: center; }
    .reject-btn {
      --mat-button-filled-container-color: var(--mat-sys-error);
      --mat-button-filled-label-text-color: var(--mat-sys-on-error);
    }
  `,
})
export class ReviewDialogComponent {
  readonly data = inject<ReviewDialogData>(MAT_DIALOG_DATA);
  private readonly ref = inject(MatDialogRef<ReviewDialogComponent, ReviewDialogResult | undefined>);

  readonly isApprove = this.data.decision === 'approve';
  readonly comment = new FormControl('', { nonNullable: true, validators: [Validators.maxLength(500)] });

  submit(): void {
    if (this.comment.invalid) {
      return;
    }
    const comment = this.comment.value.trim();
    this.ref.close(comment ? { comment } : {});
  }
}
