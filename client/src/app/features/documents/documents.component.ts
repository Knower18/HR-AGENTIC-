import { DatePipe, DecimalPipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, DestroyRef, computed, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { MatButtonModule } from '@angular/material/button';
import { MatDialog, MatDialogModule } from '@angular/material/dialog';
import { MatIconModule } from '@angular/material/icon';
import { MatTableModule } from '@angular/material/table';
import { MatTooltipModule } from '@angular/material/tooltip';
import { Subscription, timer } from 'rxjs';
import { DocumentsService } from '../../core/api/documents.service';
import { AuthService } from '../../core/auth.service';
import { HrDocumentDto } from '../../core/models';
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
import { UploadDialogComponent } from './upload-dialog.component';

const POLL_INTERVAL_MS = 3000;

/**
 * HR document library. Everyone sees the documents they are allowed to read; HR can upload,
 * reindex and delete. While any document is Pending/Processing the list polls every 3 s so the
 * status chip flips to Ready (or Failed with the error in a tooltip) without a refresh.
 */
@Component({
  selector: 'app-documents',
  imports: [
    DatePipe,
    DecimalPipe,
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
  templateUrl: './documents.component.html',
  styleUrl: './documents.component.scss',
})
export class DocumentsComponent {
  private readonly api = inject(DocumentsService);
  private readonly dialog = inject(MatDialog);
  private readonly toast = inject(ToastService);
  private readonly destroyRef = inject(DestroyRef);
  readonly isHr = inject(AuthService).isHr;

  readonly columns = computed(() =>
    this.isHr()
      ? ['name', 'category', 'confidentiality', 'roles', 'status', 'uploadDate', 'chunks', 'actions']
      : ['name', 'category', 'confidentiality', 'status', 'uploadDate', 'chunks', 'actions'],
  );

  readonly items = signal<HrDocumentDto[]>([]);
  readonly loading = signal(true);
  readonly error = signal<string | null>(null);
  readonly busyIds = signal<Set<string>>(new Set());

  readonly hasInFlight = computed(() => this.items().some((d) => d.status === 'Pending' || d.status === 'Processing'));
  readonly readyCount = computed(() => this.items().filter((d) => d.status === 'Ready').length);

  private pollSub: Subscription | null = null;

  constructor() {
    this.load();
    this.destroyRef.onDestroy(() => this.stopPolling());
  }

  load(silent = false): void {
    if (!silent) {
      this.loading.set(true);
      this.error.set(null);
    }
    this.api.list().subscribe({
      next: (docs) => {
        this.items.set(docs);
        this.loading.set(false);
        this.syncPolling();
      },
      error: (err: unknown) => {
        if (!silent) {
          this.error.set(problemMessage(err));
          this.loading.set(false);
        }
      },
    });
  }

  /** Starts polling if something is being ingested, stops when everything settled. */
  private syncPolling(): void {
    if (this.hasInFlight() && !this.pollSub) {
      this.pollSub = timer(POLL_INTERVAL_MS, POLL_INTERVAL_MS)
        .pipe(takeUntilDestroyed(this.destroyRef))
        .subscribe(() => this.load(true));
    } else if (!this.hasInFlight()) {
      this.stopPolling();
    }
  }

  private stopPolling(): void {
    this.pollSub?.unsubscribe();
    this.pollSub = null;
  }

  isBusy(id: string): boolean {
    return this.busyIds().has(id);
  }

  private setBusy(id: string, busy: boolean): void {
    this.busyIds.update((s) => {
      const next = new Set(s);
      if (busy) {
        next.add(id);
      } else {
        next.delete(id);
      }
      return next;
    });
  }

  openUpload(): void {
    this.dialog
      .open<UploadDialogComponent, void, HrDocumentDto | undefined>(UploadDialogComponent, {
        width: '600px',
        maxWidth: '95vw',
      })
      .afterClosed()
      .subscribe((doc) => {
        if (doc) {
          this.toast.success(`"${doc.name}" uploaded. Indexing has started.`);
          this.load(true);
          this.loading.set(false);
        }
      });
  }

  reindex(doc: HrDocumentDto): void {
    this.setBusy(doc.id, true);
    this.api.reindex(doc.id).subscribe({
      next: () => {
        this.toast.info(`Re-indexing "${doc.name}"…`);
        this.setBusy(doc.id, false);
        this.items.update((list) => list.map((d) => (d.id === doc.id ? { ...d, status: 'Pending', errorMessage: null } : d)));
        this.syncPolling();
      },
      error: () => this.setBusy(doc.id, false),
    });
  }

  download(doc: HrDocumentDto): void {
    this.setBusy(doc.id, true);
    this.api.download(doc.id).subscribe({
      next: (blob) => {
        const url = URL.createObjectURL(blob);
        const a = document.createElement('a');
        a.href = url;
        a.download = doc.fileName || doc.name;
        a.click();
        URL.revokeObjectURL(url);
        this.setBusy(doc.id, false);
      },
      error: () => this.setBusy(doc.id, false),
    });
  }

  confirmDelete(doc: HrDocumentDto): void {
    const data: ConfirmDialogData = {
      title: 'Delete document?',
      message: `"${doc.name}" and all of its indexed chunks will be removed. The assistant will no longer be able to cite it.`,
      confirmLabel: 'Delete',
      danger: true,
      icon: 'delete',
    };
    this.dialog
      .open<ConfirmDialogComponent, ConfirmDialogData, boolean>(ConfirmDialogComponent, { data })
      .afterClosed()
      .subscribe((ok) => {
        if (!ok) {
          return;
        }
        this.setBusy(doc.id, true);
        this.api.delete(doc.id).subscribe({
          next: () => {
            this.toast.success(`"${doc.name}" was deleted.`);
            this.items.update((list) => list.filter((d) => d.id !== doc.id));
            this.setBusy(doc.id, false);
          },
          error: () => this.setBusy(doc.id, false),
        });
      });
  }

  statusHint(doc: HrDocumentDto): string | null {
    switch (doc.status) {
      case 'Failed':
        return doc.errorMessage || 'Ingestion failed. Try re-indexing.';
      case 'Pending':
        return 'Queued for ingestion';
      case 'Processing':
        return 'Extracting, chunking and embedding…';
      case 'Ready':
        return doc.pageCount ? `${doc.pageCount} page(s), ${doc.chunkCount} chunk(s) indexed` : `${doc.chunkCount} chunk(s) indexed`;
      default:
        return null;
    }
  }

  fileIcon(doc: HrDocumentDto): string {
    const name = (doc.fileName || '').toLowerCase();
    if (name.endsWith('.pdf')) {
      return 'picture_as_pdf';
    }
    if (name.endsWith('.docx') || name.endsWith('.doc')) {
      return 'article';
    }
    return 'description';
  }

  categoryLabel(category: string): string {
    return category.replace(/([a-z])([A-Z])/g, '$1 $2');
  }
}
