import { DatePipe, DecimalPipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { FormControl, ReactiveFormsModule } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatDialog, MatDialogModule } from '@angular/material/dialog';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatIconModule } from '@angular/material/icon';
import { MatInputModule } from '@angular/material/input';
import { MatMenuModule } from '@angular/material/menu';
import { MatPaginatorModule, PageEvent } from '@angular/material/paginator';
import { MatSelectModule } from '@angular/material/select';
import { MatTableModule } from '@angular/material/table';
import { MatTooltipModule } from '@angular/material/tooltip';
import { debounceTime, distinctUntilChanged } from 'rxjs';
import { EmployeesService } from '../../core/api/employees.service';
import { EmployeeDto } from '../../core/models';
import { ToastService } from '../../core/toast.service';
import { problemMessage } from '../../core/utils/problem.util';
import {
  ConfirmDialogComponent,
  ConfirmDialogData,
  EmptyStateComponent,
  ErrorStateComponent,
  LoadingOverlayComponent,
  PageHeaderComponent,
  StatusChipComponent,
} from '../../shared';
import { EmployeeDialogComponent, EmployeeDialogData } from './employee-dialog.component';

/** HR-only employee directory: server-side search, department filter and pagination. */
@Component({
  selector: 'app-employees',
  imports: [
    DatePipe,
    DecimalPipe,
    ReactiveFormsModule,
    MatTableModule,
    MatPaginatorModule,
    MatFormFieldModule,
    MatInputModule,
    MatSelectModule,
    MatButtonModule,
    MatIconModule,
    MatMenuModule,
    MatTooltipModule,
    MatDialogModule,
    PageHeaderComponent,
    LoadingOverlayComponent,
    ErrorStateComponent,
    EmptyStateComponent,
    StatusChipComponent,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './employees.component.html',
  styleUrl: './employees.component.scss',
})
export class EmployeesComponent {
  private readonly api = inject(EmployeesService);
  private readonly dialog = inject(MatDialog);
  private readonly toast = inject(ToastService);

  readonly columns = ['code', 'name', 'department', 'jobTitle', 'joiningDate', 'balances', 'compensation', 'account', 'status', 'actions'];

  readonly search = new FormControl('', { nonNullable: true });
  readonly department = new FormControl('', { nonNullable: true });

  readonly departments = signal<string[]>([]);
  readonly items = signal<EmployeeDto[]>([]);
  readonly total = signal(0);
  readonly page = signal(1);
  readonly pageSize = signal(10);
  readonly loading = signal(true);
  readonly error = signal<string | null>(null);

  constructor() {
    this.search.valueChanges
      .pipe(debounceTime(300), distinctUntilChanged(), takeUntilDestroyed())
      .subscribe(() => {
        this.page.set(1);
        this.load();
      });
    this.department.valueChanges.pipe(takeUntilDestroyed()).subscribe(() => {
      this.page.set(1);
      this.load();
    });
    this.loadDepartments();
    this.load();
  }

  load(): void {
    this.loading.set(true);
    this.error.set(null);
    this.api
      .list({
        search: this.search.value.trim() || undefined,
        department: this.department.value || undefined,
        page: this.page(),
        pageSize: this.pageSize(),
      })
      .subscribe({
        next: (res) => {
          this.items.set(res.items);
          this.total.set(res.total);
          this.loading.set(false);
        },
        error: (err: unknown) => {
          this.error.set(problemMessage(err));
          this.loading.set(false);
        },
      });
  }

  loadDepartments(): void {
    this.api.departments().subscribe({ next: (d) => this.departments.set(d) });
  }

  onPage(e: PageEvent): void {
    this.page.set(e.pageIndex + 1);
    this.pageSize.set(e.pageSize);
    this.load();
  }

  clearFilters(): void {
    this.search.setValue('');
    this.department.setValue('');
  }

  openCreate(): void {
    this.openDialog({ mode: 'create', departments: this.departments() });
  }

  openEdit(employee: EmployeeDto): void {
    this.openDialog({ mode: 'edit', employee, departments: this.departments() });
  }

  private openDialog(data: EmployeeDialogData): void {
    this.dialog
      .open<EmployeeDialogComponent, EmployeeDialogData, EmployeeDto | undefined>(EmployeeDialogComponent, {
        data,
        width: '640px',
        maxWidth: '95vw',
        autoFocus: 'first-tabbable',
      })
      .afterClosed()
      .subscribe((result) => {
        if (result) {
          this.toast.success(data.mode === 'create' ? `${result.fullName} was added.` : `${result.fullName} was updated.`);
          this.loadDepartments();
          this.load();
        }
      });
  }

  confirmDelete(employee: EmployeeDto): void {
    const data: ConfirmDialogData = {
      title: 'Terminate employee?',
      message: `${employee.fullName} (${employee.employeeCode}) will be marked as Terminated and their user account deactivated.\nThis cannot be undone from the UI.`,
      confirmLabel: 'Terminate',
      danger: true,
      icon: 'person_off',
    };
    this.dialog
      .open<ConfirmDialogComponent, ConfirmDialogData, boolean>(ConfirmDialogComponent, { data })
      .afterClosed()
      .subscribe((ok) => {
        if (!ok) {
          return;
        }
        this.api.delete(employee.id).subscribe({
          next: () => {
            this.toast.success(`${employee.fullName} was terminated.`);
            this.load();
          },
        });
      });
  }
}
