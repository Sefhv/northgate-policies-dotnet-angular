import { ApiError, ErrorCode, ProblemDetails } from '../core/models/problem-details';

/** User-facing message per Error_Code of NFR2-2 (NFR2-5). */
export const ERROR_MESSAGES: Record<ErrorCode, string> = {
  VALIDATION_FAILED: 'Some fields are not valid. Check the highlighted fields and try again.',
  BUSINESS_NAME_REQUIRED: 'Enter the business name.',
  BUSINESS_TYPE_INVALID: 'Select one of the listed business types.',
  AGENT_ID_REQUIRED: 'Set your agent id (1 to 100 characters) in the header before continuing.',
  INSURED_VALUE_OUT_OF_RANGE: 'The insured value must be between 10,000.00 and 2,000,000.00 EUR.',
  START_DATE_OUT_OF_RANGE: 'The start date must be today or up to 60 days ahead.',
  EFFECTIVE_DATE_IN_PAST: 'The effective date cannot be earlier than today.',
  EFFECTIVE_DATE_OUT_OF_TERM: 'The effective date must fall within the policy term.',
  EFFECTIVE_DATE_BEFORE_LATEST_VERSION:
    'The effective date cannot be earlier than the effective date of the latest policy version.',
  POLICY_NOT_FOUND: 'Policy not found. Check the policy number or search for it.',
  QUOTE_NOT_FOUND: 'Quote not found. Check the link or create a new quote.',
  QUOTE_EXPIRED: 'This quote has expired. Create a new quote.',
  QUOTE_START_DATE_PASSED:
    'The start date of this quote has passed, so it can no longer be issued. Create a new quote.',
  QUOTE_ALREADY_ISSUED: 'A policy has already been issued from this quote.',
  QUOTE_PENDING_REVIEW: 'This quote must be approved before a policy can be issued.',
  QUOTE_NOT_PENDING_REVIEW: 'This quote is not waiting for review, so it cannot be approved.',
  CANCELLATION_SCHEDULED:
    'A cancellation is already scheduled for this policy. No further changes are accepted.',
  POLICY_NOT_ACTIVE: 'This policy is not active, so it cannot be changed.',
  MOVEMENT_IMMUTABLE: 'Recorded premium movements cannot be changed.',
  INTERNAL_ERROR: 'Something went wrong on our side. Try again later and quote the reference below.',
};

export const NETWORK_MESSAGE =
  'The service could not be reached. Your data has been kept; check your connection and try again.';
export const UNEXPECTED_MESSAGE =
  'The service returned an unexpected response. Your data has been kept; try again.';

/** Mapped message for a code, falling back to the Problem Details detail for unknown codes. */
export function messageForProblem(problem: ProblemDetails): string {
  const mapped = (ERROR_MESSAGES as Record<string, string | undefined>)[problem.errorCode];
  return mapped ?? problem.detail ?? UNEXPECTED_MESSAGE;
}

export function messageForError(error: ApiError): string {
  switch (error.kind) {
    case 'problem':
      return messageForProblem(error.problem);
    case 'network':
      return NETWORK_MESSAGE;
    default:
      return UNEXPECTED_MESSAGE;
  }
}
