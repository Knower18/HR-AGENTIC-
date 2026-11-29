import { LeaveStatus, LeaveType } from './enums';

export interface LeaveRequestDto {
  id: string;
  employeeId: string;
  employeeName: string;
  employeeCode: string;
  leaveType: LeaveType;
  /** Date-only, YYYY-MM-DD */
  startDate: string;
  /** Date-only, YYYY-MM-DD */
  endDate: string;
  daysRequested: number;
  reason: string | null;
  status: LeaveStatus;
  createdAt: string;
  reviewedBy: string | null;
  reviewedAt: string | null;
  reviewerComment: string | null;
}

export interface CreateLeaveRequest {
  leaveType: LeaveType;
  startDate: string;
  endDate: string;
  reason?: string;
}

export interface LeaveBalanceDto {
  annualLeaveBalance: number;
  sickLeaveBalance: number;
  pendingAnnualDays: number;
  employeeCode: string;
  fullName: string;
}

export interface ReviewLeaveRequest {
  comment?: string;
}

export interface LeaveAuditDto {
  id: string;
  action: string;
  oldStatus: LeaveStatus | null;
  newStatus: LeaveStatus | null;
  performedBy: string;
  timestamp: string;
  details: string | null;
}

export interface LeaveQuery {
  status?: LeaveStatus;
  page?: number;
  pageSize?: number;
}
