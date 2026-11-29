export type Role = 'Admin' | 'HrManager' | 'Employee';
export const ROLES: Role[] = ['Admin', 'HrManager', 'Employee'];

export type EmploymentStatus = 'Active' | 'OnLeave' | 'Terminated';
export const EMPLOYMENT_STATUSES: EmploymentStatus[] = ['Active', 'OnLeave', 'Terminated'];

export type DocumentCategory =
  | 'Handbook'
  | 'AnnualLeave'
  | 'SickLeave'
  | 'Attendance'
  | 'RemoteWork'
  | 'Benefits'
  | 'CompanyRules'
  | 'Confidential'
  | 'Other';
export const DOCUMENT_CATEGORIES: DocumentCategory[] = [
  'Handbook',
  'AnnualLeave',
  'SickLeave',
  'Attendance',
  'RemoteWork',
  'Benefits',
  'CompanyRules',
  'Confidential',
  'Other',
];

export type ConfidentialityLevel = 'Public' | 'Internal' | 'Confidential';
export const CONFIDENTIALITY_LEVELS: ConfidentialityLevel[] = ['Public', 'Internal', 'Confidential'];

export type DocumentStatus = 'Pending' | 'Processing' | 'Ready' | 'Failed';

export type LeaveType = 'Annual' | 'Sick' | 'Unpaid';
export const LEAVE_TYPES: LeaveType[] = ['Annual', 'Sick', 'Unpaid'];

export type LeaveStatus = 'Pending' | 'Approved' | 'Rejected' | 'Cancelled';
export const LEAVE_STATUSES: LeaveStatus[] = ['Pending', 'Approved', 'Rejected', 'Cancelled'];

export type PendingActionStatus = 'Pending' | 'Confirmed' | 'Cancelled' | 'Expired';
