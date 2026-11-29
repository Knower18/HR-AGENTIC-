import { EmploymentStatus, Role } from './enums';

export interface EmployeeDto {
  id: string;
  employeeCode: string;
  fullName: string;
  email: string;
  department: string;
  jobTitle: string;
  /** Date-only, YYYY-MM-DD */
  joiningDate: string;
  employmentStatus: EmploymentStatus;
  annualLeaveBalance: number;
  sickLeaveBalance: number;
  hasUserAccount: boolean;
  role: Role | null;
  /** Confidential compensation (returned only to HR roles, or for the caller's own record). Band 1–5. */
  salaryBand: number | null;
  /** Monthly base salary in NWD. */
  monthlySalary: number | null;
}

export interface CreateEmployeeRequest {
  fullName: string;
  email: string;
  department: string;
  jobTitle: string;
  joiningDate: string;
  employmentStatus?: EmploymentStatus;
  annualLeaveBalance?: number;
  sickLeaveBalance?: number;
  salaryBand?: number | null;
  monthlySalary?: number | null;
  createUserAccount?: boolean;
  password?: string;
  role?: Role;
}

export interface UpdateEmployeeRequest {
  fullName: string;
  email: string;
  department: string;
  jobTitle: string;
  joiningDate: string;
  employmentStatus: EmploymentStatus;
  annualLeaveBalance: number;
  sickLeaveBalance: number;
  salaryBand?: number | null;
  monthlySalary?: number | null;
  role?: Role;
}

export interface EmployeeQuery {
  search?: string;
  department?: string;
  page?: number;
  pageSize?: number;
}
