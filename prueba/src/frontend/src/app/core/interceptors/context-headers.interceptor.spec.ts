import { HttpClient, provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { AgentService } from '../agent.service';
import { contextHeadersInterceptor } from './context-headers.interceptor';

describe('contextHeadersInterceptor', () => {
  let http: HttpClient;
  let backend: HttpTestingController;

  beforeEach(() => {
    localStorage.clear();
    TestBed.configureTestingModule({
      providers: [
        provideHttpClient(withInterceptors([contextHeadersInterceptor])),
        provideHttpClientTesting(),
      ],
    });
    http = TestBed.inject(HttpClient);
    backend = TestBed.inject(HttpTestingController);
  });

  afterEach(() => backend.verify());

  it('adds X-Agent-Id (default agent-001) and an X-Correlation-Id to every request', () => {
    http.get('/api/reference/business-types').subscribe();
    const req = backend.expectOne('/api/reference/business-types');
    expect(req.request.headers.get('X-Agent-Id')).toBe('agent-001');
    expect(req.request.headers.get('X-Correlation-Id')).toMatch(/^[A-Za-z0-9._-]{1,64}$/);
    req.flush([]);
  });

  it('uses the selected agent and a fresh correlation id per request', () => {
    TestBed.inject(AgentService).setAgentId('agent-042');
    http.post('/api/quotes', {}).subscribe();
    http.post('/api/quotes', {}).subscribe();
    const [first, second] = backend.match('/api/quotes');
    expect(first.request.headers.get('X-Agent-Id')).toBe('agent-042');
    expect(second.request.headers.get('X-Agent-Id')).toBe('agent-042');
    expect(first.request.headers.get('X-Correlation-Id')).not.toBe(
      second.request.headers.get('X-Correlation-Id'),
    );
    first.flush({});
    second.flush({});
  });
});
