import { HttpClient, HttpContext } from '@angular/common/http';
import { Injectable, computed, inject, signal } from '@angular/core';
import { Router } from '@angular/router';
import { Observable, tap } from 'rxjs';
import { LoginRequest, LoginResponse, UserDto } from './models';

const TOKEN_KEY = 'hra.token';
const USER_KEY = 'hra.user';
const EXPIRES_KEY = 'hra.expiresAt';

/**
 * Holds the authenticated user as signals. The JWT lives in localStorage so a page refresh
 * keeps the session; the auth interceptor reads `token()` on every request.
 */
@Injectable({ providedIn: 'root' })
export class AuthService {
  private readonly http = inject(HttpClient);
  private readonly router = inject(Router);

  private readonly _user = signal<UserDto | null>(this.readStoredUser());
  private readonly _token = signal<string | null>(this.readStoredToken());

  readonly currentUser = this._user.asReadonly();
  readonly token = this._token.asReadonly();
  readonly isAuthenticated = computed(() => !!this._token() && !!this._user());
  /** Admin and HrManager share the "HR" capabilities (HrOnly policy on the backend). */
  readonly isHr = computed(() => {
    const role = this._user()?.role;
    return role === 'Admin' || role === 'HrManager';
  });
  readonly roleLabel = computed(() => {
    switch (this._user()?.role) {
      case 'Admin':
        return 'Administrator';
      case 'HrManager':
        return 'HR Manager';
      case 'Employee':
        return 'Employee';
      default:
        return '';
    }
  });

  /** `context` lets the login page suppress the global error toast and render the 401 inline. */
  login(request: LoginRequest, context?: HttpContext): Observable<LoginResponse> {
    return this.http.post<LoginResponse>('/api/auth/login', request, { context }).pipe(
      tap((res) => this.setSession(res)),
    );
  }

  /** Re-validates the stored token and refreshes the user profile. */
  refreshProfile(): Observable<UserDto> {
    return this.http.get<UserDto>('/api/auth/me').pipe(
      tap((user) => {
        this._user.set(user);
        this.safeSet(USER_KEY, JSON.stringify(user));
      }),
    );
  }

  logout(redirect = true, returnUrl?: string): void {
    this._user.set(null);
    this._token.set(null);
    this.safeRemove(TOKEN_KEY);
    this.safeRemove(USER_KEY);
    this.safeRemove(EXPIRES_KEY);
    if (redirect) {
      void this.router.navigate(['/login'], returnUrl ? { queryParams: { returnUrl } } : undefined);
    }
  }

  private setSession(res: LoginResponse): void {
    this._token.set(res.token);
    this._user.set(res.user);
    this.safeSet(TOKEN_KEY, res.token);
    this.safeSet(USER_KEY, JSON.stringify(res.user));
    this.safeSet(EXPIRES_KEY, res.expiresAt);
  }

  private readStoredToken(): string | null {
    try {
      const token = localStorage.getItem(TOKEN_KEY);
      const expires = localStorage.getItem(EXPIRES_KEY);
      if (token && expires && new Date(expires).getTime() < Date.now()) {
        localStorage.removeItem(TOKEN_KEY);
        localStorage.removeItem(USER_KEY);
        localStorage.removeItem(EXPIRES_KEY);
        return null;
      }
      return token;
    } catch {
      return null;
    }
  }

  private readStoredUser(): UserDto | null {
    try {
      const raw = localStorage.getItem(USER_KEY);
      return raw ? (JSON.parse(raw) as UserDto) : null;
    } catch {
      return null;
    }
  }

  private safeSet(key: string, value: string): void {
    try {
      localStorage.setItem(key, value);
    } catch {
      /* storage unavailable (private mode) - session will be memory-only */
    }
  }

  private safeRemove(key: string): void {
    try {
      localStorage.removeItem(key);
    } catch {
      /* ignore */
    }
  }
}
