import { Routes } from '@angular/router';
import { authGuard } from './core/guards/auth.guard';
import { hrGuard } from './core/guards/hr.guard';

export const routes: Routes = [
  {
    path: 'login',
    title: 'Sign in · HR Assist',
    loadComponent: () => import('./features/auth/login.component').then((m) => m.LoginComponent),
  },
  {
    path: '',
    canActivate: [authGuard],
    loadComponent: () => import('./layout/shell.component').then((m) => m.ShellComponent),
    children: [
      { path: '', pathMatch: 'full', redirectTo: 'dashboard' },
      {
        path: 'dashboard',
        title: 'Dashboard · HR Assist',
        loadComponent: () =>
          import('./features/dashboard/dashboard.component').then((m) => m.DashboardComponent),
      },
      {
        path: 'employees',
        title: 'Employees · HR Assist',
        canActivate: [hrGuard],
        loadComponent: () =>
          import('./features/employees/employees.component').then((m) => m.EmployeesComponent),
      },
      {
        path: 'documents',
        title: 'Documents · HR Assist',
        canActivate: [hrGuard],
        loadComponent: () =>
          import('./features/documents/documents.component').then((m) => m.DocumentsComponent),
      },
      {
        path: 'assistant',
        title: 'Assistant · HR Assist',
        loadComponent: () =>
          import('./features/assistant/assistant.component').then((m) => m.AssistantComponent),
      },
      {
        path: 'leave',
        title: 'My leave · HR Assist',
        loadComponent: () =>
          import('./features/leave/my-requests.component').then((m) => m.MyRequestsComponent),
      },
      {
        path: 'leave/approvals',
        title: 'Leave approvals · HR Assist',
        canActivate: [hrGuard],
        loadComponent: () =>
          import('./features/leave/approvals.component').then((m) => m.ApprovalsComponent),
      },
    ],
  },
  { path: '**', redirectTo: 'dashboard' },
];
