// RFC 7807 Problem Details as returned by the Policy_API (NFR2-1, NFR2-3).

export type ErrorCode =
  | 'VALIDATION_FAILED'
  | 'BUSINESS_NAME_REQUIRED'
  | 'BUSINESS_TYPE_INVALID'
  | 'AGENT_ID_REQUIRED'
  | 'INSURED_VALUE_OUT_OF_RANGE'
  | 'START_DATE_OUT_OF_RANGE'
  | 'EFFECTIVE_DATE_IN_PAST'
  | 'EFFECTIVE_DATE_OUT_OF_TERM'
  | 'EFFECTIVE_DATE_BEFORE_LATEST_VERSION'
  | 'POLICY_NOT_FOUND'
  | 'QUOTE_NOT_FOUND'
  | 'QUOTE_EXPIRED'
  | 'QUOTE_START_DATE_PASSED'
  | 'QUOTE_ALREADY_ISSUED'
  | 'QUOTE_PENDING_REVIEW'
  | 'QUOTE_NOT_PENDING_REVIEW'
  | 'CANCELLATION_SCHEDULED'
  | 'POLICY_NOT_ACTIVE'
  | 'MOVEMENT_IMMUTABLE'
  | 'INTERNAL_ERROR';

/** Closed list of NFR2-2, in the order of the spec. */
export const ERROR_CODES: readonly ErrorCode[] = [
  'VALIDATION_FAILED',
  'BUSINESS_NAME_REQUIRED',
  'BUSINESS_TYPE_INVALID',
  'AGENT_ID_REQUIRED',
  'INSURED_VALUE_OUT_OF_RANGE',
  'START_DATE_OUT_OF_RANGE',
  'EFFECTIVE_DATE_IN_PAST',
  'EFFECTIVE_DATE_OUT_OF_TERM',
  'EFFECTIVE_DATE_BEFORE_LATEST_VERSION',
  'POLICY_NOT_FOUND',
  'QUOTE_NOT_FOUND',
  'QUOTE_EXPIRED',
  'QUOTE_START_DATE_PASSED',
  'QUOTE_ALREADY_ISSUED',
  'QUOTE_PENDING_REVIEW',
  'QUOTE_NOT_PENDING_REVIEW',
  'CANCELLATION_SCHEDULED',
  'POLICY_NOT_ACTIVE',
  'MOVEMENT_IMMUTABLE',
  'INTERNAL_ERROR',
];

export interface FieldErrorEntry {
  errorCode: string;
  message: string;
}

export interface ProblemDetails {
  type: string;
  title: string;
  status: number;
  detail: string;
  errorCode: string;
  traceId: string;
  errors?: Record<string, FieldErrorEntry[]>;
}

/** The single error type every API call fails with (see apiErrorInterceptor). */
export type ApiError =
  | { kind: 'problem'; problem: ProblemDetails }
  | { kind: 'network' }
  | { kind: 'unexpected'; status: number };

export function isApiError(value: unknown): value is ApiError {
  if (typeof value !== 'object' || value === null) return false;
  const kind = (value as { kind?: unknown }).kind;
  return kind === 'problem' || kind === 'network' || kind === 'unexpected';
}

/** Normalises anything thrown by an HTTP call into an ApiError. */
export function toApiError(value: unknown): ApiError {
  return isApiError(value) ? value : { kind: 'unexpected', status: 0 };
}
