import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { AbstractControl, FormBuilder, ReactiveFormsModule, ValidationErrors, Validators } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatDatepickerModule } from '@angular/material/datepicker';
import { MAT_DIALOG_DATA, MatDialogModule, MatDialogRef } from '@angular/material/dialog';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatIconModule } from '@angular/material/icon';
import { MatInputModule } from '@angular/material/input';
import { MatProgressSpinnerModule } from '@angular/material/progress-spinner';
import { MatSelectModule } from '@angular/material/select';
import { LeaveService } from '../../core/api/leave.service';
import { skipErrorSnackbar } from '../../core/error.interceptor';
import { LEAVE_TYPES, LeaveBalanceDto, LeaveRequestDto, LeaveType } from '../../core/models';
import { inclusiveDays, toDateOnly } from '../../core/utils/date.util';
import { getProblem, problemMessage } from '../../core/utils/problem.util';

export interface NewRequestDialogData {
  balance: LeaveBalanceDto | null;
}

function dateRangeValidator(group: AbstractControl): ValidationErrors | null {
  const start = group.get('start')?.value as Date | null;
  const end = group.get('end')?.value as Date | null;
  if (start && end && end < start) {
    return { range: true };
  }
  return null;
}

/**
 * New leave request. Client-side checks (required, end >= start) run first; business rules
 * (balance, overlap) come back from the API as 422 / 409 ProblemDetails and are shown inline.
 */
@Component({
  selector: 'app-new-request-dialog',
  imports: [
    ReactiveFormsModule,
    MatDialogModule,
    MatFormFieldModule,
    MatInputModule,
    MatSelectModule,
    MatDatepickerModule,
    MatButtonModule,
    MatIconModule,
    MatProgressSpinnerModule,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './new-request-dialog.component.html',
  styleUrl: './new-request-dialog.component.scss',
})
export class NewRequestDialogComponent {
  private readonly fb = inject(FormBuilder);
  private readonly api = inject(LeaveService);
  private readonly ref = inject(MatDialogRef<NewRequestDialogComponent, LeaveRequestDto | undefined>);
  readonly data = inject<NewRequestDialogData>(MAT_DIALOG_DATA);

  readonly leaveTypes = LEAVE_TYPES;
  readonly today = new Date();
  readonly submitting = signal(false);
  readonly error = signal<string | null>(null);
  readonly errorTitle = signal<string | null>(null);

  readonly form = this.fb.nonNullable.group({
    leaveType: ['Annual' as LeaveType, [Validators.required]],
    range: this.fb.group(
      {
        start: this.fb.control<Date | null>(null, [Validators.required]),
        end: this.fb.control<Date | null>(null, [Validators.required]),
      },
      { validators: [dateRangeValidator] },
    ),
    reason: ['', [Validators.maxLength(500)]],
  });

  private readonly formValue = toSignal(this.form.valueChanges, { initialValue: this.form.value });

  /** Calendar days in the selected range (the API computes the authoritative daysRequested). */
  readonly days = computed(() => {
    const v = this.formValue();
    return inclusiveDays(v.range?.start ?? null, v.range?.end ?? null);
  });

  readonly availableForType = computed<number | null>(() => {
    const type = this.formValue().leaveType;
    const b = this.data.balance;
    if (!b) {
      return null;
    }
    if (type === 'Annual') {
      return b.annualLeaveBalance;
    }
    if (type === 'Sick') {
      return b.sickLeaveBalance;
    }
    return null;
  });

  readonly exceedsBalance = computed(() => {
    const available = this.availableForType();
    return available !== null && this.days() > available;
  });

  submit(): void {
    if (this.form.invalid || this.submitting()) {
      this.form.markAllAsTouched();
      return;
    }
    const v = this.form.getRawValue();
    this.submitting.set(true);
    this.error.set(null);
    this.errorTitle.set(null);

    this.api
      .create(
        {
          leaveType: v.leaveType,
          startDate: toDateOnly(v.range.start),
          endDate: toDateOnly(v.range.end),
          reason: v.reason.trim() || undefined,
        },
        skipErrorSnackbar(),
      )
      .subscribe({
        next: (created) => this.ref.close(created),
        error: (err: unknown) => {
          this.submitting.set(false);
          const problem = getProblem(err);
          this.errorTitle.set(problem?.title ?? null);
          this.error.set(problemMessage(err, 'The request could not be submitted.'));
        },
      });
  }
}
