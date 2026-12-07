import { HttpClient, provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { ApiError, ProblemDetails } from '../models/problem-details';
import { API_TIMEOUT_MS, apiErrorInterceptor } from './api-error.interceptor';

describe('apiErrorInterceptor', () => {
  let http: HttpClient;
  let backend: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [provideHttpClient(withInterceptors([apiErrorInterceptor])), provideHttpClientTesting()],
    });
    http = TestBed.inject(HttpClient);
    backend = TestBed.inject(HttpTestingController);
  });

  afterEach(() => {
    vi.useRealTimers();
    backend.verify();
  });

  function capture(): { error: ApiError | null } {
    const box: { error: ApiError | null } = { error: null };
    http.get('/api/policies/NGC-2026-999999').subscribe({ error: (e: ApiError) => (box.error = e) });
    return box;
  }

  it('maps a Problem Details body to kind "problem"', () => {
    const problem: ProblemDetails = {
      type: 'https://northgate.example/errors/policy-not-found',
      title: 'Policy not found',
      status: 404,
      detail: 'No policy NGC-2026-999999.',
      errorCode: 'POLICY_NOT_FOUND',
      traceId: 'trace-1',
    };
    const box = capture();
    backend.expectOne('/api/policies/NGC-2026-999999').flush(problem, { status: 404, statusText: 'Not Found' });
    expect(box.error).toEqual({ kind: 'problem', problem });
  });

  it('maps a connection failure (status 0) to kind "network"', () => {
    const box = capture();
    backend.expectOne('/api/policies/NGC-2026-999999').error(new ProgressEvent('error'), { status: 0 });
    expect(box.error).toEqual({ kind: 'network' });
  });

  it('maps a non-Problem Details body to kind "unexpected" with the status', () => {
    const box = capture();
    backend
      .expectOne('/api/policies/NGC-2026-999999')
      .flush('<html>Bad gateway</html>', { status: 502, statusText: 'Bad Gateway' });
    expect(box.error).toEqual({ kind: 'unexpected', status: 502 });
  });

  it('maps no response within 30 seconds to kind "network"', () => {
    vi.useFakeTimers();
    const box = capture();
    const req = backend.expectOne('/api/policies/NGC-2026-999999');
    vi.advanceTimersByTime(API_TIMEOUT_MS + 1);
    expect(box.error).toEqual({ kind: 'network' });
    expect(req.cancelled).toBe(true);
  });
});
