import { HttpErrorResponse, HttpInterceptorFn } from '@angular/common/http';
import { TimeoutError, catchError, throwError, timeout } from 'rxjs';
import { ApiError, ProblemDetails } from '../models/problem-details';

/** Foundation Assumptions: no response within 30 seconds counts as failed. */
export const API_TIMEOUT_MS = 30_000;

/** Converts every HTTP failure into one ApiError shape (NFR2-5..7). */
export const apiErrorInterceptor: HttpInterceptorFn = (req, next) =>
  next(req).pipe(
    timeout(API_TIMEOUT_MS),
    catchError((error: unknown) => throwError(() => toApiErrorFromHttp(error))),
  );

export function toApiErrorFromHttp(error: unknown): ApiError {
  if (error instanceof TimeoutError) return { kind: 'network' };
  if (error instanceof HttpErrorResponse) {
    const body = parseBody(error.error);
    if (isProblemDetails(body)) return { kind: 'problem', problem: body };
    if (error.status === 0) return { kind: 'network' };
    return { kind: 'unexpected', status: error.status };
  }
  return { kind: 'unexpected', status: 0 };
}

function parseBody(body: unknown): unknown {
  if (typeof body !== 'string') return body;
  try {
    return JSON.parse(body);
  } catch {
    return body;
  }
}

function isProblemDetails(body: unknown): body is ProblemDetails {
  return (
    typeof body === 'object' &&
    body !== null &&
    typeof (body as { errorCode?: unknown }).errorCode === 'string'
  );
}
