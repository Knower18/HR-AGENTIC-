import { HttpClient, HttpContext } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import { DocumentChunkDto, HrDocumentDto, UploadDocumentRequest } from '../models';

@Injectable({ providedIn: 'root' })
export class DocumentsService {
  private readonly http = inject(HttpClient);
  private readonly base = '/api/documents';

  list(): Observable<HrDocumentDto[]> {
    return this.http.get<HrDocumentDto[]>(this.base);
  }

  get(id: string): Observable<HrDocumentDto> {
    return this.http.get<HrDocumentDto>(`${this.base}/${id}`);
  }

  /** multipart/form-data: file, name, category, confidentialityLevel, allowedRoles (repeated). */
  upload(request: UploadDocumentRequest, context?: HttpContext): Observable<HrDocumentDto> {
    const form = new FormData();
    form.append('file', request.file, request.file.name);
    form.append('name', request.name);
    form.append('category', request.category);
    form.append('confidentialityLevel', request.confidentialityLevel);
    for (const role of request.allowedRoles) {
      form.append('allowedRoles', role);
    }
    return this.http.post<HrDocumentDto>(this.base, form, { context });
  }

  reindex(id: string): Observable<void> {
    return this.http.post<void>(`${this.base}/${id}/reindex`, {});
  }

  delete(id: string): Observable<void> {
    return this.http.delete<void>(`${this.base}/${id}`);
  }

  download(id: string): Observable<Blob> {
    return this.http.get(`${this.base}/${id}/download`, { responseType: 'blob' });
  }

  chunks(id: string): Observable<DocumentChunkDto[]> {
    return this.http.get<DocumentChunkDto[]>(`${this.base}/${id}/chunks`);
  }
}
