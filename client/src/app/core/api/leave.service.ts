import { HttpClient, HttpContext, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import {
  CreateLeaveRequest,
  LeaveAuditDto,
  LeaveBalanceDto,
  LeaveQuery,
  LeaveRequestDto,
  PagedResult,
  ReviewLeaveRequest,
} from '../models';

@Injectable({ providedIn: 'root' })
export class LeaveService {
  private readonly http = inject(HttpClient);
  private readonly base = '/api/leave-requests';

  /** My own requests, newest first. */
  mine(): Observable<LeaveRequestDto[]> {
    return this.http.get<LeaveRequestDto[]>(this.base);
  }

  balance(): Observable<LeaveBalanceDto> {
    return this.http.get<LeaveBalanceDto>(`${this.base}/balance`);
  }

  /** `context` lets the caller suppress the global error snackbar and render 422/409 inline. */
  create(request: CreateLeaveRequest, context?: HttpContext): Observable<LeaveRequestDto> {
    return this.http.post<LeaveRequestDto>(this.base, request, { context });
  }

  get(id: string): Observable<LeaveRequestDto> {
    return this.http.get<LeaveRequestDto>(`${this.base}/${id}`);
  }

  cancel(id: string): Observable<LeaveRequestDto> {
    return this.http.post<LeaveRequestDto>(`${this.base}/${id}/cancel`, {});
  }

  /** HR: all requests, optionally filtered by status. */
  all(query: LeaveQuery = {}): Observable<PagedResult<LeaveRequestDto>> {
    let params = new HttpParams()
      .set('page', String(query.page ?? 1))
      .set('pageSize', String(query.pageSize ?? 20));
    if (query.status) {
      params = params.set('status', query.status);
    }
    return this.http.get<PagedResult<LeaveRequestDto>>(`${this.base}/all`, { params });
  }

  approve(id: string, request: ReviewLeaveRequest = {}): Observable<LeaveRequestDto> {
    return this.http.post<LeaveRequestDto>(`${this.base}/${id}/approve`, request);
  }

  reject(id: string, request: ReviewLeaveRequest = {}): Observable<LeaveRequestDto> {
    return this.http.post<LeaveRequestDto>(`${this.base}/${id}/reject`, request);
  }

  audit(id: string): Observable<LeaveAuditDto[]> {
    return this.http.get<LeaveAuditDto[]>(`${this.base}/${id}/audit`);
  }
}
