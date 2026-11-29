import { BreakpointObserver } from '@angular/cdk/layout';
import { DatePipe } from '@angular/common';
import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  computed,
  inject,
  signal,
} from '@angular/core';
import { takeUntilDestroyed, toSignal } from '@angular/core/rxjs-interop';
import { MatBadgeModule } from '@angular/material/badge';
import { MatButtonModule } from '@angular/material/button';
import { MatDividerModule } from '@angular/material/divider';
import { MatIconModule } from '@angular/material/icon';
import { MatListModule } from '@angular/material/list';
import { MatMenuModule } from '@angular/material/menu';
import { MatSidenavModule } from '@angular/material/sidenav';
import { MatToolbarModule } from '@angular/material/toolbar';
import { MatTooltipModule } from '@angular/material/tooltip';
import { NavigationEnd, Router, RouterLink, RouterLinkActive, RouterOutlet } from '@angular/router';
import { filter, map, timer } from 'rxjs';
import { NotificationsService } from '../core/api/notifications.service';
import { AuthService } from '../core/auth.service';
import { NotificationDto } from '../core/models';

interface NavItem {
  label: string;
  icon: string;
  route: string;
  hrOnly?: boolean;
  exact?: boolean;
}

const NAV_ITEMS: NavItem[] = [
  { label: 'Dashboard', icon: 'space_dashboard', route: '/dashboard' },
  { label: 'Assistant', icon: 'smart_toy', route: '/assistant' },
  { label: 'My leave', icon: 'event_available', route: '/leave', exact: true },
  { label: 'Leave approvals', icon: 'fact_check', route: '/leave/approvals', hrOnly: true },
  { label: 'Employees', icon: 'group', route: '/employees', hrOnly: true },
  { label: 'Documents', icon: 'description', route: '/documents', hrOnly: true },
];

/**
 * Application frame: Material sidenav + toolbar. The nav is role-aware (HR-only entries hidden
 * for employees), the bell shows the unread notification count and the user menu signs out.
 * Below 960px the sidenav switches to "over" mode and closes after navigation.
 */
@Component({
  selector: 'app-shell',
  imports: [
    RouterOutlet,
    RouterLink,
    RouterLinkActive,
    DatePipe,
    MatSidenavModule,
    MatToolbarModule,
    MatListModule,
    MatIconModule,
    MatButtonModule,
    MatBadgeModule,
    MatMenuModule,
    MatDividerModule,
    MatTooltipModule,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './shell.component.html',
  styleUrl: './shell.component.scss',
})
export class ShellComponent {
  private readonly auth = inject(AuthService);
  private readonly notificationsApi = inject(NotificationsService);
  private readonly breakpoints = inject(BreakpointObserver);
  private readonly router = inject(Router);
  private readonly destroyRef = inject(DestroyRef);

  readonly user = this.auth.currentUser;
  readonly isHr = this.auth.isHr;
  readonly roleLabel = this.auth.roleLabel;

  readonly isHandset = toSignal(
    this.breakpoints.observe('(max-width: 959.98px)').pipe(map((r) => r.matches)),
    { initialValue: false },
  );
  readonly sidenavOpened = signal(true);

  readonly navItems = computed(() => NAV_ITEMS.filter((n) => !n.hrOnly || this.isHr()));

  readonly notifications = signal<NotificationDto[]>([]);
  readonly unreadCount = computed(() => this.notifications().filter((n) => !n.isRead).length);
  readonly notificationsLoading = signal(false);

  readonly initials = computed(() => {
    const name = this.user()?.fullName ?? '';
    return name
      .split(' ')
      .filter(Boolean)
      .slice(0, 2)
      .map((p) => p[0]?.toUpperCase() ?? '')
      .join('');
  });

  constructor() {
    // Keep the sidenav state in sync with the viewport.
    this.breakpoints
      .observe('(max-width: 959.98px)')
      .pipe(takeUntilDestroyed())
      .subscribe((r) => this.sidenavOpened.set(!r.matches));

    // Close the drawer after navigating on small screens.
    this.router.events
      .pipe(filter((e) => e instanceof NavigationEnd), takeUntilDestroyed())
      .subscribe(() => {
        if (this.isHandset()) {
          this.sidenavOpened.set(false);
        }
      });

    // Poll notifications every 30 s (cheap, keeps the badge fresh after approvals).
    timer(0, 30_000)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe(() => this.loadNotifications());
  }

  toggleSidenav(): void {
    this.sidenavOpened.update((v) => !v);
  }

  loadNotifications(): void {
    this.notificationsLoading.set(true);
    this.notificationsApi.list().subscribe({
      next: (items) => {
        this.notifications.set(items.slice(0, 15));
        this.notificationsLoading.set(false);
      },
      error: () => this.notificationsLoading.set(false),
    });
  }

  markRead(n: NotificationDto, event?: Event): void {
    event?.stopPropagation();
    if (n.isRead) {
      return;
    }
    this.notifications.update((list) => list.map((x) => (x.id === n.id ? { ...x, isRead: true } : x)));
    this.notificationsApi.markRead(n.id).subscribe({ error: () => this.loadNotifications() });
  }

  markAllRead(event?: Event): void {
    event?.stopPropagation();
    if (this.unreadCount() === 0) {
      return;
    }
    this.notifications.update((list) => list.map((x) => ({ ...x, isRead: true })));
    this.notificationsApi.markAllRead().subscribe({ error: () => this.loadNotifications() });
  }

  logout(): void {
    this.auth.logout();
  }
}
