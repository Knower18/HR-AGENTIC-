import { Role } from './enums';

export interface UserDto {
  id: string;
  email: string;
  role: Role;
  fullName: string;
  employeeId: string | null;
  employeeCode: string | null;
}

export interface LoginRequest {
  email: string;
  password: string;
}

export interface LoginResponse {
  token: string;
  expiresAt: string;
  user: UserDto;
}
