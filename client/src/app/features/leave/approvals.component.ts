import { DatePipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { MatButtonModule } from '@angular/material/button';
import { MatDialog, MatDialogModule } from '@angular/material/dialog';
import { MatIconModule } from '@angular/material/icon';
import { MatPaginatorModule, PageEvent } from '@angular/material/paginator';
import { MatProgressSpinnerModule } from '@angular/material/progress-spinner';
import { MatTableModule } from '@angular/material/table';
import { MatTabsModule } from '@angular/material/tabs';
import { MatTooltipModule } from '@angular/material/tooltip';
import { LeaveService } from '../../core/api/leave.service';
import { LeaveAuditDto, LeaveRequestDto, LeaveStatus } from '../../core/models';
import { ToastService } from '../../core/toast.service';
import { problemMessage } from '../../core/utils/problem.util';
import {
  EmptyStateComponent,
  ErrorStateComponent,
  LoadingOverlayComponent,
  PageHeaderComponent,
  StatusChipComponent,
} from '../../shared';
import { ReviewDialogComponent, ReviewDialogData, ReviewDialogResult } from './review-dialog.component';

interface TabDef {
  label: string;
  status: LeaveStatus | null;
  icon: string;
}

const TABS: TabDef[] = [
  { label: 'Pending', status: 'Pending', icon: 'hourglass_top' },
  { label: 'Approved', status: 'Approved', icon: 'check_circle' },
  { label: 'Rejected', status: 'Rejected', icon: 'cancel' },
  { label: 'All', status: null, icon: 'list' },
];

interface AuditState {
  loading: boolean;
  error: string | null;
  items: LeaveAuditDto[];
}

/** HR approvals queue: status tabs, approve / reject with comment and an expandable audit trail. */
@Component({
  selector: 'app-approvals',
  imports: [
    DatePipe,
    MatTabsModule,
    MatTableModule,
    MatPaginatorModule,
    MatButtonModule,
    MatIconModule,
    MatTooltipModule,
    MatDialogModule,
    MatProgressSpinnerModule,
    PageHeaderComponent,
    LoadingOverlayComponent,
    ErrorStateComponent,
    EmptyStateComponent,
    StatusChipComponent,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './approvals.component.html',
  styleUrl: './approvals.component.scss',
})
export class ApprovalsComponent {
  private readonly api = inject(LeaveService);
  private readonly dialog = inject(MatDialog);
  private readonly toast = inject(ToastService);

  readonly tabs = TABS;
  readonly columns = ['expand', 'employee', 'type', 'dates', 'days', 'reason', 'status', 'submitted', 'actions'];

  readonly tabIndex = signal(0);
  readonly items = signal<LeaveRequestDto[]>([]);
  readonly total = signal(0);
  readonly page = signal(1);
  readonly pageSize = signal(10);
  readonly loading = signal(true);
  readonly error = signal<string | null>(null);
  readonly busyId = signal<string | null>(null);

  readonly expandedId = signal<string | null>(null);
  readonly audits = signal<Record<string, AuditState>>({});

  constructor() {
    this.load();
  }

  get currentStatus(): LeaveStatus | null {
    return this.tabs[this.tabIndex()]?.status ?? null;
  }

  onTabChange(index: number): void {
    this.tabIndex.set(index);
    this.page.set(1);
    this.expandedId.set(null);
    this.load();
  }

  onPage(e: PageEvent): void {
    this.page.set(e.pageIndex + 1);
    this.pageSize.set(e.pageSize);
    this.expandedId.set(null);
    this.load();
  }

  load(): void {
    this.loading.set(true);
    this.error.set(null);
    this.api
      .all({ status: this.currentStatus ?? undefined, page: this.page(), pageSize: this.pageSize() })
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

  isExpanded(r: LeaveRequestDto): boolean {
    return this.expandedId() === r.id;
  }

  toggle(r: LeaveRequestDto): void {
    if (this.expandedId() === r.id) {
      this.expandedId.set(null);
      return;
    }
    this.expandedId.set(r.id);
    this.loadAudit(r.id);
  }

  audit(id: string): AuditState | undefined {
    return this.audits()[id];
  }

  loadAudit(id: string): void {
    this.audits.update((a) => ({ ...a, [id]: { loading: true, error: null, items: a[id]?.items ?? [] } }));
    this.api.audit(id).subscribe({
      next: (items) => this.audits.update((a) => ({ ...a, [id]: { loading: false, error: null, items } })),
      error: (err: unknown) =>
        this.audits.update((a) => ({ ...a, [id]: { loading: false, error: problemMessage(err), items: [] } })),
    });
  }

  review(r: LeaveRequestDto, decision: 'approve' | 'reject', event?: Event): void {
    event?.stopPropagation();
    const data: ReviewDialogData = { request: r, decision };
    this.dialog
      .open<ReviewDialogComponent, ReviewDialogData, ReviewDialogResult | undefined>(ReviewDialogComponent, {
        data,
        width: '520px',
        maxWidth: '95vw',
      })
      .afterClosed()
      .subscribe((result) => {
        if (!result) {
          return;
        }
        this.busyId.set(r.id);
        const call$ = decision === 'approve' ? this.api.approve(r.id, result) : this.api.reject(r.id, result);
        call$.subscribe({
          next: (updated) => {
            this.toast.success(`${updated.employeeName}'s request was ${updated.status.toLowerCase()}.`);
            this.busyId.set(null);
            this.load();
            if (this.expandedId() === r.id) {
              this.loadAudit(r.id);
            }
          },
          error: () => {
            this.busyId.set(null);
            // 409 (already reviewed / concurrent): refresh so the row reflects reality.
            this.load();
          },
        });
      });
  }

  auditIcon(a: LeaveAuditDto): string {
    switch (a.newStatus) {
      case 'Approved':
        return 'check_circle';
      case 'Rejected':
        return 'cancel';
      case 'Cancelled':
        return 'block';
      case 'Pending':
        return 'add_circle';
      default:
        return 'history';
    }
  }
}
