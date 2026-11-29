import { ChangeDetectionStrategy, Component, inject, signal } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { MatButtonModule } from '@angular/material/button';
import { MatFormFieldModule } from '@angular/material/form-field';
import { MatIconModule } from '@angular/material/icon';
import { MatInputModule } from '@angular/material/input';
import { MatProgressSpinnerModule } from '@angular/material/progress-spinner';
import { MatTooltipModule } from '@angular/material/tooltip';
import { ActivatedRoute, Router } from '@angular/router';
import { AuthService } from '../../core/auth.service';
import { skipErrorSnackbar } from '../../core/error.interceptor';
import { problemMessage } from '../../core/utils/problem.util';

interface DemoAccount {
  label: string;
  email: string;
  password: string;
  role: string;
  hint?: string;
}

/** Seeded accounts from API-CONTRACT.md: one click fills the form for a quick demo. */
const DEMO_ACCOUNTS: DemoAccount[] = [
  { label: 'Admin', email: 'admin@demo-hr.local', password: 'Admin123!', role: 'Admin' },
  { label: 'HR Manager', email: 'hr.manager@demo-hr.local', password: 'Manager123!', role: 'HrManager' },
  { label: 'Sara Ahmed', email: 'sara.ahmed@demo-hr.local', password: 'Employee123!', role: 'Employee', hint: 'EMP-1001' },
  { label: 'Omar Khalil', email: 'omar.khalil@demo-hr.local', password: 'Employee123!', role: 'Employee', hint: 'EMP-1002' },
  { label: 'Lina Hassan', email: 'lina.hassan@demo-hr.local', password: 'Employee123!', role: 'Employee', hint: 'EMP-1003 · 2 days balance' },
];

@Component({
  selector: 'app-login',
  imports: [
    ReactiveFormsModule,
    MatFormFieldModule,
    MatInputModule,
    MatButtonModule,
    MatIconModule,
    MatProgressSpinnerModule,
    MatTooltipModule,
  ],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './login.component.html',
  styleUrl: './login.component.scss',
})
export class LoginComponent {
  private readonly fb = inject(FormBuilder);
  private readonly auth = inject(AuthService);
  private readonly router = inject(Router);
  private readonly route = inject(ActivatedRoute);

  readonly demoAccounts = DEMO_ACCOUNTS;
  readonly loading = signal(false);
  readonly error = signal<string | null>(null);
  readonly hidePassword = signal(true);

  readonly form = this.fb.nonNullable.group({
    email: ['', [Validators.required, Validators.email]],
    password: ['', [Validators.required]],
  });

  constructor() {
    if (this.auth.isAuthenticated()) {
      void this.router.navigateByUrl('/dashboard');
    }
  }

  fill(account: DemoAccount): void {
    this.form.setValue({ email: account.email, password: account.password });
    this.error.set(null);
  }

  submit(): void {
    if (this.form.invalid || this.loading()) {
      this.form.markAllAsTouched();
      return;
    }
    this.loading.set(true);
    this.error.set(null);

    // "skip snackbar" context: the 401 is rendered inline under the form instead of a toast.
    this.auth
      .login(this.form.getRawValue(), skipErrorSnackbar())
      .subscribe({
        next: () => {
          const returnUrl = this.route.snapshot.queryParamMap.get('returnUrl') || '/dashboard';
          void this.router.navigateByUrl(returnUrl);
        },
        error: (err: unknown) => {
          this.loading.set(false);
          this.error.set(problemMessage(err, 'Invalid email or password.'));
        },
      });
  }
}
