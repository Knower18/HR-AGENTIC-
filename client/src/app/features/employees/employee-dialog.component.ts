import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { MatAutocompleteModule } from '@angular/material/autocomplete';
import { MatButtonModule } from '@angular/material/button';
import { MatCheckboxModule } from '@angular/material/checkbox';
import { MatDatepickerModule } from '@angular/material/datepicker';
import { MAT_DIALOG_DATA, MatDialogModule, MatDialogRef } from '@angular/material/dialog';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatIconModule } from '@angular/material/icon';
import { MatInputModule } from '@angular/material/input';
import { MatProgressSpinnerModule } from '@angular/material/progress-spinner';
import { MatSelectModule } from '@angular/material/select';
import { EmployeesService } from '../../core/api/employees.service';
import { skipErrorSnackbar } from '../../core/error.interceptor';
import {
  CreateEmployeeRequest,
  EMPLOYMENT_STATUSES,
  EmployeeDto,
  EmploymentStatus,
  ROLES,
  Role,
  UpdateEmployeeRequest,
} from '../../core/models';
import { parseDateOnly, toDateOnly } from '../../core/utils/date.util';
import { problemMessage } from '../../core/utils/problem.util';

export interface EmployeeDialogData {
  mode: 'create' | 'edit';
  employee?: EmployeeDto;
  departments: string[];
}

/**
 * Create / edit employee. In create mode an optional user account (password + role) can be
 * provisioned in the same call. Dates are sent as YYYY-MM-DD (see date.util).
 */
@Component({
  selector: 'app-employee-dialog',
  imports: [
    ReactiveFormsModule,
    MatDialogModule,
    MatFormFieldModule,
    MatInputModule,
    MatSelectModule,
    MatDatepickerModule,
    MatCheckboxModule,
    MatButtonModule,
    MatIconModule,
    MatAutocompleteModule,
    MatProgressSpinnerModule,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './employee-dialog.component.html',
})
export class EmployeeDialogComponent {
  private readonly fb = inject(FormBuilder);
  private readonly api = inject(EmployeesService);
  private readonly ref = inject(MatDialogRef<EmployeeDialogComponent, EmployeeDto | undefined>);
  readonly data = inject<EmployeeDialogData>(MAT_DIALOG_DATA);

  readonly isEdit = this.data.mode === 'edit';
  readonly statuses = EMPLOYMENT_STATUSES;
  readonly roles = ROLES;
  readonly saving = signal(false);
  readonly error = signal<string | null>(null);
  readonly hidePassword = signal(true);

  readonly form = this.fb.nonNullable.group({
    fullName: [this.data.employee?.fullName ?? '', [Validators.required, Validators.maxLength(200)]],
    email: [this.data.employee?.email ?? '', [Validators.required, Validators.email]],
    department: [this.data.employee?.department ?? '', [Validators.required]],
    jobTitle: [this.data.employee?.jobTitle ?? '', [Validators.required]],
    joiningDate: this.fb.control<Date | null>(parseDateOnly(this.data.employee?.joiningDate) ?? new Date(), [Validators.required]),
    employmentStatus: [this.data.employee?.employmentStatus ?? ('Active' as EmploymentStatus), [Validators.required]],
    annualLeaveBalance: [this.data.employee?.annualLeaveBalance ?? 21, [Validators.required, Validators.min(0), Validators.max(365)]],
    sickLeaveBalance: [this.data.employee?.sickLeaveBalance ?? 10, [Validators.required, Validators.min(0), Validators.max(365)]],
    salaryBand: this.fb.control<number | null>(this.data.employee?.salaryBand ?? null, [Validators.min(1), Validators.max(5)]),
    monthlySalary: this.fb.control<number | null>(this.data.employee?.monthlySalary ?? null, [Validators.min(0)]),
    createUserAccount: [false],
    password: [''],
    role: this.fb.control<Role | null>(this.data.employee?.role ?? 'Employee'),
  });

  readonly filteredDepartments = signal<string[]>(this.data.departments);

  constructor() {
    // Password is only required when provisioning a user account.
    this.form.controls.createUserAccount.valueChanges.pipe(takeUntilDestroyed()).subscribe((create) => {
      const pwd = this.form.controls.password;
      pwd.setValidators(create ? [Validators.required, Validators.minLength(8)] : []);
      pwd.updateValueAndValidity();
    });

    this.form.controls.department.valueChanges.pipe(takeUntilDestroyed()).subscribe((value) => {
      const v = (value ?? '').toLowerCase();
      this.filteredDepartments.set(this.data.departments.filter((d) => d.toLowerCase().includes(v)));
    });
  }

  get showRole(): boolean {
    return this.isEdit ? !!this.data.employee?.hasUserAccount : this.form.controls.createUserAccount.value;
  }

  submit(): void {
    if (this.form.invalid || this.saving()) {
      this.form.markAllAsTouched();
      return;
    }
    this.saving.set(true);
    this.error.set(null);
    const v = this.form.getRawValue();
    const base = {
      fullName: v.fullName.trim(),
      email: v.email.trim(),
      department: v.department.trim(),
      jobTitle: v.jobTitle.trim(),
      joiningDate: toDateOnly(v.joiningDate),
      employmentStatus: v.employmentStatus,
      annualLeaveBalance: Number(v.annualLeaveBalance),
      sickLeaveBalance: Number(v.sickLeaveBalance),
      salaryBand: v.salaryBand === null || v.salaryBand === undefined || (v.salaryBand as unknown) === '' ? null : Number(v.salaryBand),
      monthlySalary: v.monthlySalary === null || v.monthlySalary === undefined || (v.monthlySalary as unknown) === '' ? null : Number(v.monthlySalary),
    };

    const request$ =
      this.isEdit && this.data.employee
        ? this.api.update(
            this.data.employee.id,
            { ...base, ...(this.showRole && v.role ? { role: v.role } : {}) } satisfies UpdateEmployeeRequest,
            skipErrorSnackbar(),
          )
        : this.api.create(
            {
              ...base,
              ...(v.createUserAccount
                ? { createUserAccount: true, password: v.password, role: v.role ?? 'Employee' }
                : {}),
            } satisfies CreateEmployeeRequest,
            skipErrorSnackbar(),
          );

    request$.subscribe({
      next: (employee) => this.ref.close(employee),
      error: (err: unknown) => {
        this.saving.set(false);
        this.error.set(problemMessage(err));
      },
    });
  }
}
