import { Role } from './enums';

export interface HrDashboardSummary {
  employees: number;
  pendingLeaveRequests: number;
  documents: number;
  documentsReady: number;
  approvedThisMonth: number;
}

export interface EmployeeDashboardSummary {
  annualLeaveBalance: number;
  sickLeaveBalance: number;
  pendingRequests: number;
  approvedRequests: number;
  unreadNotifications: number;
}

export interface DashboardSummary {
  role: Role;
  hr?: HrDashboardSummary | null;
  employee?: EmployeeDashboardSummary | null;
}
