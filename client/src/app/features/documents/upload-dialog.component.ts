import { DecimalPipe } from '@angular/common';
import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatDialogModule, MatDialogRef } from '@angular/material/dialog';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatIconModule } from '@angular/material/icon';
import { MatInputModule } from '@angular/material/input';
import { MatProgressSpinnerModule } from '@angular/material/progress-spinner';
import { MatSelectModule } from '@angular/material/select';
import { DocumentsService } from '../../core/api/documents.service';
import { skipErrorSnackbar } from '../../core/error.interceptor';
import {
  CONFIDENTIALITY_LEVELS,
  ConfidentialityLevel,
  DOCUMENT_CATEGORIES,
  DocumentCategory,
  HrDocumentDto,
  ROLES,
  Role,
} from '../../core/models';
import { problemMessage } from '../../core/utils/problem.util';

const ACCEPTED_EXTENSIONS = ['.pdf', '.docx', '.txt'];
const MAX_SIZE_BYTES = 25 * 1024 * 1024;

/** Upload dialog: file picker (pdf/docx/txt), name, category, confidentiality and allowed roles. */
@Component({
  selector: 'app-upload-dialog',
  imports: [
    DecimalPipe,
    ReactiveFormsModule,
    MatDialogModule,
    MatFormFieldModule,
    MatInputModule,
    MatSelectModule,
    MatButtonModule,
    MatIconModule,
    MatProgressSpinnerModule,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './upload-dialog.component.html',
  styleUrl: './upload-dialog.component.scss',
})
export class UploadDialogComponent {
  private readonly fb = inject(FormBuilder);
  private readonly api = inject(DocumentsService);
  private readonly ref = inject(MatDialogRef<UploadDialogComponent, HrDocumentDto | undefined>);

  readonly categories = DOCUMENT_CATEGORIES;
  readonly levels = CONFIDENTIALITY_LEVELS;
  readonly roles = ROLES;
  readonly accept = ACCEPTED_EXTENSIONS.join(',');

  readonly file = signal<File | null>(null);
  readonly fileError = signal<string | null>(null);
  readonly dragging = signal(false);
  readonly uploading = signal(false);
  readonly error = signal<string | null>(null);

  readonly form = this.fb.nonNullable.group({
    name: ['', [Validators.required, Validators.maxLength(200)]],
    category: ['Handbook' as DocumentCategory, [Validators.required]],
    confidentialityLevel: ['Internal' as ConfidentialityLevel, [Validators.required]],
    allowedRoles: [['Admin', 'HrManager', 'Employee'] as Role[], [Validators.required]],
  });

  onFileInput(event: Event): void {
    const input = event.target as HTMLInputElement;
    this.pick(input.files?.[0] ?? null);
    input.value = '';
  }

  onDrop(event: DragEvent): void {
    event.preventDefault();
    this.dragging.set(false);
    this.pick(event.dataTransfer?.files?.[0] ?? null);
  }

  onDragOver(event: DragEvent): void {
    event.preventDefault();
    this.dragging.set(true);
  }

  private pick(file: File | null): void {
    this.fileError.set(null);
    if (!file) {
      return;
    }
    const ext = file.name.toLowerCase().slice(file.name.lastIndexOf('.'));
    if (!ACCEPTED_EXTENSIONS.includes(ext)) {
      this.fileError.set('Only PDF, DOCX and TXT files are supported.');
      return;
    }
    if (file.size > MAX_SIZE_BYTES) {
      this.fileError.set('File is too large (max 25 MB).');
      return;
    }
    this.file.set(file);
    if (!this.form.controls.name.value) {
      this.form.controls.name.setValue(file.name.replace(/\.[^.]+$/, ''));
    }
  }

  clearFile(): void {
    this.file.set(null);
  }

  categoryLabel(category: string): string {
    return category.replace(/([a-z])([A-Z])/g, '$1 $2');
  }

  roleLabel(role: Role): string {
    return role === 'HrManager' ? 'HR Manager' : role;
  }

  submit(): void {
    const file = this.file();
    if (!file) {
      this.fileError.set('Please choose a file.');
    }
    if (this.form.invalid || !file || this.uploading()) {
      this.form.markAllAsTouched();
      return;
    }
    this.uploading.set(true);
    this.error.set(null);
    const v = this.form.getRawValue();
    this.api
      .upload(
        {
          file,
          name: v.name.trim(),
          category: v.category,
          confidentialityLevel: v.confidentialityLevel,
          allowedRoles: v.allowedRoles,
        },
        skipErrorSnackbar(),
      )
      .subscribe({
        next: (doc) => this.ref.close(doc),
        error: (err: unknown) => {
          this.uploading.set(false);
          this.error.set(problemMessage(err, 'Upload failed.'));
        },
      });
  }
}
