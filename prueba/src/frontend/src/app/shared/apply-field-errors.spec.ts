import { FormControl, FormGroup } from '@angular/forms';
import { ProblemDetails } from '../core/models/problem-details';
import { applyFieldErrors, clearServerErrors } from './apply-field-errors';

function problem(errors: ProblemDetails['errors']): ProblemDetails {
  return {
    type: 'https://northgate.example/errors/validation-failed',
    title: 'Validation failed',
    status: 400,
    detail: 'One or more fields are invalid.',
    errorCode: 'VALIDATION_FAILED',
    traceId: 'trace-1',
    errors,
  };
}

describe('applyFieldErrors', () => {
  it('sets { server: message } on matching controls, keeps values and returns unmatched messages', () => {
    const form = new FormGroup({
      businessName: new FormControl('   '),
      insuredValue: new FormControl(5000),
    });

    const unmatched = applyFieldErrors(
      form,
      problem({
        businessName: [{ errorCode: 'BUSINESS_NAME_REQUIRED', message: 'Business name is required.' }],
        insuredValue: [{ errorCode: 'INSURED_VALUE_OUT_OF_RANGE', message: 'Out of range.' }],
        somethingElse: [{ errorCode: 'VALIDATION_FAILED', message: 'Unknown field problem.' }],
      }),
    );

    expect(form.controls.businessName.errors).toEqual({ server: 'Business name is required.' });
    expect(form.controls.insuredValue.errors).toEqual({ server: 'Out of range.' });
    expect(form.controls.businessName.touched).toBe(true);
    expect(form.getRawValue()).toEqual({ businessName: '   ', insuredValue: 5000 });
    expect(unmatched).toEqual(['Unknown field problem.']);
  });

  it('returns an empty list when the problem has no errors member', () => {
    const form = new FormGroup({ reason: new FormControl('x') });
    expect(applyFieldErrors(form, problem(undefined))).toEqual([]);
    expect(form.controls.reason.errors).toBeNull();
  });

  it('clearServerErrors removes only server errors', () => {
    const form = new FormGroup({ reason: new FormControl('') });
    form.controls.reason.setErrors({ server: 'Bad', required: true });
    clearServerErrors(form);
    expect(form.controls.reason.errors).toEqual({ required: true });
  });
});
