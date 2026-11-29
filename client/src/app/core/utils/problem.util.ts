import { HttpErrorResponse } from '@angular/common/http';
import { ProblemDetails } from '../models';

function isProblemDetails(value: unknown): value is ProblemDetails {
  return typeof value === 'object' && value !== null && ('title' in value || 'detail' in value || 'errors' in value);
}

/** Extracts the ProblemDetails body from an HttpErrorResponse, if present. */
export function getProblem(error: unknown): ProblemDetails | null {
  if (error instanceof HttpErrorResponse && isProblemDetails(error.error)) {
    return error.error;
  }
  return null;
}

/** Produces a single human-readable message for an API error. */
export function problemMessage(error: unknown, fallback = 'Something went wrong. Please try again.'): string {
  const problem = getProblem(error);
  if (problem) {
    if (problem.errors) {
      const first = Object.values(problem.errors).flat().find((m) => !!m);
      if (first) {
        return first;
      }
    }
    return problem.detail || problem.title || fallback;
  }
  if (error instanceof HttpErrorResponse) {
    if (error.status === 0) {
      return 'Cannot reach the server. Is the API running?';
    }
    if (error.status === 401) {
      return 'Your session has expired. Please sign in again.';
    }
    if (error.status === 403) {
      return 'You are not allowed to perform this action.';
    }
    if (error.status === 404) {
      return 'The requested resource was not found.';
    }
    return `${fallback} (HTTP ${error.status})`;
  }
  return fallback;
}
