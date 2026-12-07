import { AbstractControl, FormGroup } from '@angular/forms';
import { ProblemDetails } from '../core/models/problem-details';

/**
 * NFR2-6: puts each Problem Details `errors` entry on the control with the same name as
 * `{ server: message }` and returns the messages that matched no control (for the general panel).
 * Values are never touched.
 */
export function applyFieldErrors(form: FormGroup, problem: ProblemDetails): string[] {
  const unmatched: string[] = [];
  const errors = problem.errors ?? {};
  for (const [key, entries] of Object.entries(errors)) {
    const message = (entries ?? []).map((e) => e.message).join(' ');
    if (!message) continue;
    const control = findControl(form, key);
    if (control) {
      control.setErrors({ ...(control.errors ?? {}), server: message });
      control.markAsTouched();
    } else {
      unmatched.push(message);
    }
  }
  return unmatched;
}

/** Removes previous `server` errors before a new submit. */
export function clearServerErrors(form: FormGroup): void {
  for (const control of Object.values(form.controls)) {
    if (control.errors?.['server']) {
      const { server: _removed, ...rest } = control.errors;
      control.setErrors(Object.keys(rest).length ? rest : null);
    }
  }
}

function findControl(form: FormGroup, key: string): AbstractControl | null {
  const direct = form.get(key);
  if (direct) return direct;
  const lower = key.toLowerCase();
  const name = Object.keys(form.controls).find((k) => k.toLowerCase() === lower);
  return name ? form.controls[name] : null;
}
