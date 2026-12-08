import { HttpErrorResponse } from '@angular/common/http';
import { ProblemDetails } from './models';

/** Human-readable message from an API error (RFC 9457 problem details when available). */
export function problemMessage(error: unknown, fallback = 'Something went wrong. Please try again.'): string {
  if (error instanceof HttpErrorResponse) {
    const problem = error.error as ProblemDetails | null;
    return problem?.detail ?? problem?.title ?? fallback;
  }
  return fallback;
}
