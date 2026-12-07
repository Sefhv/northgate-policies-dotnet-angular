import { ChangeDetectionStrategy, Component, computed, effect, inject, input, output, signal } from '@angular/core';
import { NonNullableFormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { PoliciesApi } from '../../core/api/policies-api';
import { EndorsementResponse, PolicyHistory } from '../../core/models/api-models';
import { ApiError, toApiError } from '../../core/models/problem-details';
import { applyFieldErrors, clearServerErrors } from '../../shared/apply-field-errors';
import { todayInLondon } from '../../shared/dates';
import { ErrorPanelComponent } from '../../shared/error-panel/error-panel.component';
import { FieldErrorComponent } from '../../shared/field-error.component';
import { MoneyPipe } from '../../shared/money.pipe';
import { policyChangeBlockedReason } from './policy-actions';

/** R03-UI endorsement form (EP-05). */
@Component({
  selector: 'app-endorse-form',
  changeDetection: ChangeDetectionStrategy.Eager,
  imports: [ReactiveFormsModule, ErrorPanelComponent, FieldErrorComponent, MoneyPipe],
  template: `
    <section class="card">
      <h2>Change insured value</h2>
      @if (blockedReason(); as reason) {
        <p class="muted" data-testid="endorse-blocked">{{ reason }}</p>
      }
      <form [formGroup]="form" (ngSubmit)="submit()" novalidate>
        <fieldset [disabled]="!!blockedReason() || submitting()">
          <div class="field">
            <label for="endorse-insuredValue">New insured value (EUR)</label>
            <input id="endorse-insuredValue" type="number" step="0.01" formControlName="insuredValue"
                   aria-describedby="endorse-insuredValue-error" />
            <app-field-error [control]="form.controls.insuredValue" label="Insured value"
                             errorId="endorse-insuredValue-error" />
          </div>
          <div class="field">
            <label for="endorse-effectiveDate">Effective date</label>
            <input id="endorse-effectiveDate" type="date" formControlName="effectiveDate"
                   aria-describedby="endorse-effectiveDate-error" />
            <app-field-error [control]="form.controls.effectiveDate" label="Effective date"
                             errorId="endorse-effectiveDate-error" />
          </div>
          <div class="field">
            <label for="endorse-reason">Reason</label>
            <input id="endorse-reason" type="text" formControlName="reason" maxlength="500"
                   aria-describedby="endorse-reason-error" />
            <app-field-error [control]="form.controls.reason" label="Reason" errorId="endorse-reason-error" />
          </div>
          <app-error-panel [error]="error()" [extraMessages]="unmatched()" />
          <button type="submit">{{ submitting() ? 'Saving…' : 'Endorse' }}</button>
        </fieldset>
      </form>
      @if (result(); as r) {
        <p class="success" role="status">
          Version {{ r.version.versionNumber }} created. New annual premium {{ r.version.annualPremium | money }};
          adjustment {{ r.movement.amount | money }}; premium in force {{ r.premiumInForce | money }}.
        </p>
      }
    </section>
  `,
})
export class EndorseForm {
  private readonly fb = inject(NonNullableFormBuilder);
  private readonly api = inject(PoliciesApi);

  readonly policy = input.required<PolicyHistory>();
  readonly done = output<EndorsementResponse>();

  readonly error = signal<ApiError | null>(null);
  readonly unmatched = signal<string[]>([]);
  readonly submitting = signal(false);
  readonly result = signal<EndorsementResponse | null>(null);
  readonly blockedReason = computed(() => policyChangeBlockedReason(this.policy()));

  readonly form = this.fb.group({
    insuredValue: this.fb.control<number | null>(null, Validators.required),
    effectiveDate: [todayInLondon(), Validators.required],
    reason: ['', [Validators.required, Validators.maxLength(500)]],
  });

  constructor() {
    // Pre-fill with the current insured value the first time a policy arrives.
    effect(() => {
      const p = this.policy();
      if (this.form.controls.insuredValue.value === null && !this.form.dirty) {
        this.form.controls.insuredValue.setValue(p.insuredValue);
      }
    });
  }

  submit(): void {
    if (this.submitting() || this.blockedReason()) return;
    clearServerErrors(this.form);
    this.error.set(null);
    this.unmatched.set([]);
    if (this.form.invalid) {
      this.form.markAllAsTouched();
      return;
    }
    const v = this.form.getRawValue();
    this.submitting.set(true);
    this.api
      .endorse(this.policy().policyNumber, {
        insuredValue: v.insuredValue,
        effectiveDate: v.effectiveDate,
        reason: v.reason,
      })
      .subscribe({
        next: (r) => {
          this.submitting.set(false);
          this.result.set(r);
          this.form.reset({ insuredValue: r.version.insuredValue, effectiveDate: todayInLondon(), reason: '' });
          this.done.emit(r);
        },
        error: (e: unknown) => {
          this.submitting.set(false);
          const error = toApiError(e);
          if (error.kind === 'problem') this.unmatched.set(applyFieldErrors(this.form, error.problem));
          this.error.set(error);
        },
      });
  }
}
