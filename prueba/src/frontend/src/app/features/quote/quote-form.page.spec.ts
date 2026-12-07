import { provideHttpClient, withInterceptors } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { provideRouter } from '@angular/router';
import { apiErrorInterceptor } from '../../core/interceptors/api-error.interceptor';
import { contextHeadersInterceptor } from '../../core/interceptors/context-headers.interceptor';
import { ProblemDetails } from '../../core/models/problem-details';
import { QuoteFormPage } from './quote-form.page';

describe('QuoteFormPage', () => {
  let backend: HttpTestingController;

  beforeEach(async () => {
    localStorage.clear();
    await TestBed.configureTestingModule({
      imports: [QuoteFormPage],
      providers: [
        provideRouter([]),
        provideHttpClient(withInterceptors([contextHeadersInterceptor, apiErrorInterceptor])),
        provideHttpClientTesting(),
      ],
    }).compileComponents();
    backend = TestBed.inject(HttpTestingController);
  });

  afterEach(() => backend.verify());

  async function setup() {
    const fixture = TestBed.createComponent(QuoteFormPage);
    fixture.detectChanges();
    backend.expectOne('/api/reference/business-types').flush([
      { code: 'Office', name: 'Office', ratePerThousand: 1.2 },
      { code: 'Restaurant', name: 'Restaurant', ratePerThousand: 3.4 },
    ]);
    backend.expectOne('/api/review-rule').flush({
      generalThreshold: 1000000,
      highRiskThreshold: 250000,
      highRiskBusinessTypes: ['Restaurant', 'Workshop'],
    });
    await fixture.whenStable();
    fixture.detectChanges();
    return fixture;
  }

  it('loads business types from EP-09 and shows the review rule from EP-10', async () => {
    const fixture = await setup();
    const el = fixture.nativeElement as HTMLElement;
    const options = Array.from(el.querySelectorAll('#businessType option')).map((o) => o.textContent?.trim());
    expect(options).toContain('Restaurant (3.40 per 1,000)');
    expect(el.querySelector('[data-testid="review-rule"]')?.textContent).toContain(
      'Review needed above 1,000,000.00, or above 250,000.00 for Restaurant, Workshop.',
    );
  });

  it('shows field errors and the reference from a Problem Details response, keeping entered values', async () => {
    const fixture = await setup();
    const page = fixture.componentInstance;
    page.form.setValue({
      businessName: 'Casa Lola',
      businessType: 'Office',
      insuredValue: 5000,
      startDate: '2026-04-07',
    });
    page.submit();

    const req = backend.expectOne('/api/quotes');
    expect(req.request.method).toBe('POST');
    expect(req.request.body).toEqual({
      businessName: 'Casa Lola',
      businessType: 'Office',
      insuredValue: 5000,
      startDate: '2026-04-07',
    });
    const problem: ProblemDetails = {
      type: 'https://northgate.example/errors/insured-value-out-of-range',
      title: 'Insured value out of range',
      status: 422,
      detail: 'Insured value must be between 10,000.00 and 2,000,000.00.',
      errorCode: 'INSURED_VALUE_OUT_OF_RANGE',
      traceId: 'trace-abc-123',
      errors: {
        insuredValue: [
          { errorCode: 'INSURED_VALUE_OUT_OF_RANGE', message: 'insuredValue must be between 10,000.00 and 2,000,000.00.' },
        ],
      },
    };
    req.flush(problem, { status: 422, statusText: 'Unprocessable Entity' });
    await fixture.whenStable();
    fixture.detectChanges();

    const el = fixture.nativeElement as HTMLElement;
    expect(el.querySelector('#insuredValue-error')?.textContent).toContain(
      'insuredValue must be between 10,000.00 and 2,000,000.00.',
    );
    const panel = el.querySelector('form .error-panel')?.textContent ?? '';
    expect(panel).toContain('Insured value out of range');
    expect(panel).toContain('The insured value must be between 10,000.00 and 2,000,000.00 EUR.');
    expect(panel).toContain('Reference: trace-abc-123');
    expect(page.form.getRawValue()).toEqual({
      businessName: 'Casa Lola',
      businessType: 'Office',
      insuredValue: 5000,
      startDate: '2026-04-07',
    });
  });

  it('shows the network message when the service cannot be reached', async () => {
    const fixture = await setup();
    const page = fixture.componentInstance;
    page.form.setValue({ businessName: 'A', businessType: 'Office', insuredValue: 20000, startDate: '2026-04-07' });
    page.submit();
    backend.expectOne('/api/quotes').error(new ProgressEvent('error'), { status: 0 });
    await fixture.whenStable();
    fixture.detectChanges();
    const panel = (fixture.nativeElement as HTMLElement).querySelector('form .error-panel')?.textContent ?? '';
    expect(panel).toContain('could not be reached');
    expect(page.form.controls.businessName.value).toBe('A');
  });
});
