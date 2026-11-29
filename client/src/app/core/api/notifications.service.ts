import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import { NotificationDto } from '../models';

@Injectable({ providedIn: 'root' })
export class NotificationsService {
  private readonly http = inject(HttpClient);
  private readonly base = '/api/notifications';

  list(unreadOnly = false): Observable<NotificationDto[]> {
    const params = unreadOnly ? new HttpParams().set('unreadOnly', 'true') : undefined;
    return this.http.get<NotificationDto[]>(this.base, { params });
  }

  markRead(id: string): Observable<void> {
    return this.http.post<void>(`${this.base}/${id}/read`, {});
  }

  markAllRead(): Observable<void> {
    return this.http.post<void>(`${this.base}/read-all`, {});
  }
}
