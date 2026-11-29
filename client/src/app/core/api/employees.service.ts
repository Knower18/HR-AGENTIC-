import { HttpClient, HttpContext, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import {
  CreateEmployeeRequest,
  EmployeeDto,
  EmployeeQuery,
  PagedResult,
  UpdateEmployeeRequest,
} from '../models';

@Injectable({ providedIn: 'root' })
export class EmployeesService {
  private readonly http = inject(HttpClient);
  private readonly base = '/api/employees';

  list(query: EmployeeQuery = {}): Observable<PagedResult<EmployeeDto>> {
    let params = new HttpParams()
      .set('page', String(query.page ?? 1))
      .set('pageSize', String(query.pageSize ?? 20));
    if (query.search) {
      params = params.set('search', query.search);
    }
    if (query.department) {
      params = params.set('department', query.department);
    }
    return this.http.get<PagedResult<EmployeeDto>>(this.base, { params });
  }

  me(): Observable<EmployeeDto> {
    return this.http.get<EmployeeDto>(`${this.base}/me`);
  }

  get(id: string): Observable<EmployeeDto> {
    return this.http.get<EmployeeDto>(`${this.base}/${id}`);
  }

  /** `context` lets the dialog suppress the global toast and show 400/409 details inline. */
  create(request: CreateEmployeeRequest, context?: HttpContext): Observable<EmployeeDto> {
    return this.http.post<EmployeeDto>(this.base, request, { context });
  }

  update(id: string, request: UpdateEmployeeRequest, context?: HttpContext): Observable<EmployeeDto> {
    return this.http.put<EmployeeDto>(`${this.base}/${id}`, request, { context });
  }

  delete(id: string): Observable<void> {
    return this.http.delete<void>(`${this.base}/${id}`);
  }

  departments(): Observable<string[]> {
    return this.http.get<string[]>(`${this.base}/departments`);
  }
}
