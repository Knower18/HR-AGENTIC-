import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { MatDialog, MatDialogModule } from '@angular/material/dialog';
import { MatIconModule } from '@angular/material/icon';
import { MatTableModule } from '@angular/material/table';
import { MatTooltipModule } from '@angular/material/tooltip';
import { forkJoin, of } from 'rxjs';
import { catchError } from 'rxjs/operators';
import { LeaveService } from '../../core/api/leave.service';
import { LeaveBalanceDto, LeaveRequestDto } from '../../core/models';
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
import { NewRequestDialogComponent, NewRequestDialogData } from './new-request-dialog.component';

/** Employee view of their own leave: balances, history and the "New request" flow. */
@Component({
  selector: 'app-my-requests',
  imports: [
    DatePipe,
    MatTableModule,
    MatButtonModule,
    MatIconModule,
    MatTooltipModule,
    MatDialogModule,
    PageHeaderComponent,
    LoadingOverlayComponent,
    ErrorStateComponent,
    EmptyStateComponent,
    StatusChipComponent,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './my-requests.component.html',
  styleUrl: './my-requests.component.scss',
})
export class MyRequestsComponent {
  private readonly api = inject(LeaveService);
  private readonly dialog = inject(MatDialog);
  private readonly toast = inject(ToastService);

  readonly columns = ['type', 'dates', 'days', 'reason', 'status', 'reviewed', 'actions'];

  readonly loading = signal(true);
  readonly error = signal<string | null>(null);
  readonly balance = signal<LeaveBalanceDto | null>(null);
  readonly balanceError = signal(false);
  readonly requests = signal<LeaveRequestDto[]>([]);
  readonly cancellingId = signal<string | null>(null);

  constructor() {
    this.load();
  }

  load(): void {
    this.loading.set(true);
    this.error.set(null);
    forkJoin({
      requests: this.api.mine(),
      balance: this.api.balance().pipe(
        catchError(() => {
          // A user without an employee record (e.g. admin) gets 404: hide the cards instead of failing.
          this.balanceError.set(true);
          return of(null);
        }),
      ),
    }).subscribe({
      next: ({ requests, balance }) => {
        this.requests.set(requests);
        this.balance.set(balance);
        this.loading.set(false);
      },
      error: (err: unknown) => {
        this.error.set(problemMessage(err));
        this.loading.set(false);
      },
    });
  }

  openNewRequest(): void {
    const data: NewRequestDialogData = { balance: this.balance() };
    this.dialog
      .open<NewRequestDialogComponent, NewRequestDialogData, LeaveRequestDto | undefined>(NewRequestDialogComponent, {
        data,
        width: '560px',
        maxWidth: '95vw',
      })
      .afterClosed()
      .subscribe((created) => {
        if (created) {
          this.toast.success(`Leave request submitted (${created.daysRequested} day${created.daysRequested === 1 ? '' : 's'}).`);
          this.load();
        }
      });
  }

  confirmCancel(request: LeaveRequestDto): void {
    const data: ConfirmDialogData = {
      title: 'Cancel this request?',
      message: `Your ${request.leaveType.toLowerCase()} leave request for ${request.startDate} to ${request.endDate} will be cancelled.`,
      confirmLabel: 'Cancel request',
      cancelLabel: 'Keep it',
      danger: true,
      icon: 'event_busy',
    };
    this.dialog
      .open<ConfirmDialogComponent, ConfirmDialogData, boolean>(ConfirmDialogComponent, { data })
      .afterClosed()
      .subscribe((ok) => {
        if (!ok) {
          return;
        }
        this.cancellingId.set(request.id);
        this.api.cancel(request.id).subscribe({
          next: () => {
            this.toast.success('Request cancelled.');
            this.cancellingId.set(null);
            this.load();
          },
          error: () => this.cancellingId.set(null),
        });
      });
  }
}
