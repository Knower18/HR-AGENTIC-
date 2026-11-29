import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, computed, inject, signal } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { MatIconModule } from '@angular/material/icon';
import { MatTableModule } from '@angular/material/table';
import { RouterLink } from '@angular/router';
import { forkJoin, of } from 'rxjs';
import { catchError } from 'rxjs/operators';
import { DashboardService } from '../../core/api/dashboard.service';
import { LeaveService } from '../../core/api/leave.service';
import { NotificationsService } from '../../core/api/notifications.service';
import { AuthService } from '../../core/auth.service';
import { DashboardSummary, LeaveRequestDto, NotificationDto } from '../../core/models';
import { problemMessage } from '../../core/utils/problem.util';
import {
  EmptyStateComponent,
  ErrorStateComponent,
  LoadingOverlayComponent,
  PageHeaderComponent,
  StatusChipComponent,
} from '../../shared';

/**
 * Role-aware landing page. HR sees organisation-wide counters and the pending approvals queue;
 * employees see their balances, their recent requests and unread notifications.
 * Data comes from GET /dashboard/summary plus the relevant list endpoints.
 */
@Component({
  selector: 'app-dashboard',
  imports: [
    DatePipe,
    RouterLink,
    MatIconModule,
    MatButtonModule,
    MatTableModule,
    PageHeaderComponent,
    LoadingOverlayComponent,
    ErrorStateComponent,
    EmptyStateComponent,
    StatusChipComponent,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './dashboard.component.html',
  styleUrl: './dashboard.component.scss',
})
export class DashboardComponent {
  private readonly dashboardApi = inject(DashboardService);
  private readonly leaveApi = inject(LeaveService);
  private readonly notificationsApi = inject(NotificationsService);
  private readonly auth = inject(AuthService);

  readonly user = this.auth.currentUser;
  readonly isHr = this.auth.isHr;

  readonly loading = signal(true);
  readonly error = signal<string | null>(null);
  readonly summary = signal<DashboardSummary | null>(null);
  readonly requests = signal<LeaveRequestDto[]>([]);
  readonly notifications = signal<NotificationDto[]>([]);

  readonly hrColumns = ['employee', 'type', 'dates', 'days', 'status'];
  readonly myColumns = ['type', 'dates', 'days', 'status'];

  readonly greeting = (() => {
    const h = new Date().getHours();
    return h < 12 ? 'Good morning' : h < 18 ? 'Good afternoon' : 'Good evening';
  })();
  readonly firstName = computed(() => (this.user()?.fullName ?? '').split(' ')[0] ?? '');

  constructor() {
    this.load();
  }

  load(): void {
    this.loading.set(true);
    this.error.set(null);

    const requests$ = this.isHr()
      ? this.leaveApi.all({ status: 'Pending', page: 1, pageSize: 8 }).pipe(
          catchError(() => of({ items: [] as LeaveRequestDto[], total: 0, page: 1, pageSize: 8 })),
        )
      : this.leaveApi.mine().pipe(catchError(() => of([] as LeaveRequestDto[])));

    forkJoin({
      summary: this.dashboardApi.summary(),
      requests: requests$,
      notifications: this.isHr()
        ? of([] as NotificationDto[])
        : this.notificationsApi.list(true).pipe(catchError(() => of([] as NotificationDto[]))),
    }).subscribe({
      next: ({ summary, requests, notifications }) => {
        this.summary.set(summary);
        this.requests.set(Array.isArray(requests) ? requests.slice(0, 8) : requests.items);
        this.notifications.set(notifications.slice(0, 5));
        this.loading.set(false);
      },
      error: (err: unknown) => {
        this.error.set(problemMessage(err));
        this.loading.set(false);
      },
    });
  }
}
