import { ERROR_CODES, ProblemDetails } from '../core/models/problem-details';
import { ERROR_MESSAGES, NETWORK_MESSAGE, UNEXPECTED_MESSAGE, messageForError, messageForProblem } from './error-messages';

describe('error messages', () => {
  it('has a non-empty message for every Error_Code of NFR2-2 (20 codes)', () => {
    expect(ERROR_CODES.length).toBe(20);
    for (const code of ERROR_CODES) {
      expect(ERROR_MESSAGES[code], code).toBeTruthy();
    }
    expect(Object.keys(ERROR_MESSAGES).sort()).toEqual([...ERROR_CODES].sort());
  });

  const base: ProblemDetails = {
    type: 't',
    title: 'Title',
    status: 409,
    detail: 'Server detail text',
    errorCode: 'QUOTE_EXPIRED',
    traceId: 'trace',
  };

  it('uses the mapped message for a known code', () => {
    expect(messageForProblem(base)).toBe(ERROR_MESSAGES.QUOTE_EXPIRED);
  });

  it('falls back to detail for an unknown code', () => {
    expect(messageForProblem({ ...base, errorCode: 'SOMETHING_NEW' })).toBe('Server detail text');
  });

  it('has messages for network and unexpected failures (NFR2-7)', () => {
    expect(messageForError({ kind: 'network' })).toBe(NETWORK_MESSAGE);
    expect(messageForError({ kind: 'unexpected', status: 502 })).toBe(UNEXPECTED_MESSAGE);
  });
});
