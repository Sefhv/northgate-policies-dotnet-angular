import { ChangeDetectionStrategy, Component, computed, inject, input, output, signal } from '@angular/core';
import { toSignal } from '@angular/core/rxjs-interop';
import { NonNullableFormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { PoliciesApi } from '../../core/api/policies-api';
import { CancellationResponse, PolicyHistory } from '../../core/models/api-models';
import { ApiError, toApiError } from '../../core/models/problem-details';
import { applyFieldErrors, clearServerErrors } from '../../shared/apply-field-errors';
import { todayInLondon } from '../../shared/dates';
import { ErrorPanelComponent } from '../../shared/error-panel/error-panel.component';
import { FieldErrorComponent } from '../../shared/field-error.component';
import { MoneyPipe } from '../../shared/money.pipe';
import { policyChangeBlockedReason } from './policy-actions';

/** "Immediate"/"Scheduled" text shown before submit (R04-UI-2). */
export function cancellationModeText(effectiveDate: string, today: string): string {
  if (!effectiveDate) return '';
  if (effectiveDate === today) return 'Immediate: the policy is cancelled today';
  if (effectiveDate > today) return `Scheduled: the policy stays Active until ${effectiveDate}`;
  return 'The effective date is in the past and will be rejected.';
}

/** R04-UI cancellation form (EP-06). */
@Component({
  selector: 'app-cancel-form',
  changeDetection: ChangeDetectionStrategy.Eager,
  imports: [ReactiveFormsModule, ErrorPanelComponent, FieldErrorComponent, MoneyPipe],
  template: `
    <section class="card">
      <h2>Cancel policy</h2>
      @if (blockedReason(); as reason) {
        <p class="muted" data-testid="cancel-blocked">{{ reason }}</p>
      }
      <form [formGroup]="form" (ngSubmit)="submit()" novalidate>
        <fieldset [disabled]="!!blockedReason() || submitting()">
          <div class="field">
            <label for="cancel-effectiveDate">Effective date</label>
            <input id="cancel-effectiveDate" type="date" formControlName="effectiveDate"
                   aria-describedby="cancel-mode cancel-effectiveDate-error" />
            <app-field-error [control]="form.controls.effectiveDate" label="Effective date"
                             errorId="cancel-effectiveDate-error" />
            @if (!blockedReason()) {
              <p id="cancel-mode" class="info" aria-live="polite">{{ modeText() }}</p>
            }
          </div>
          <div class="field">
            <label for="cancel-reason">Reason</label>
            <input id="cancel-reason" type="text" formControlName="reason" maxlength="500"
                   aria-describedby="cancel-reason-error" />
            <app-field-error [control]="form.controls.reason" label="Reason" errorId="cancel-reason-error" />
          </div>
          <app-error-panel [error]="error()" [extraMessages]="unmatched()" />
          <button type="submit" class="danger">{{ submitting() ? 'Cancelling…' : 'Cancel policy' }}</button>
        </fieldset>
      </form>
      @if (result(); as r) {
        <p class="success" role="status">
          Status {{ r.status }}{{ r.cancellationScheduled ? ' (cancellation scheduled for ' + r.cancellationEffectiveDate + ')' : '' }}.
          Refund {{ refund(r) | money }}; premium in force {{ r.premiumInForce | money }}.
        </p>
      }
    </section>
  `,
})
export class CancelForm {
  private readonly fb = inject(NonNullableFormBuilder);
  private readonly api = inject(PoliciesApi);

  readonly policy = input.required<PolicyHistory>();
  readonly done = output<CancellationResponse>();

  readonly error = signal<ApiError | null>(null);
  readonly unmatched = signal<string[]>([]);
  readonly submitting = signal(false);
  readonly result = signal<CancellationResponse | null>(null);
  readonly blockedReason = computed(() => policyChangeBlockedReason(this.policy()));

  readonly form = this.fb.group({
    effectiveDate: [todayInLondon(), Validators.required],
    reason: ['', [Validators.required, Validators.maxLength(500)]],
  });

  private readonly effectiveDate = toSignal(this.form.controls.effectiveDate.valueChanges, {
    initialValue: this.form.controls.effectiveDate.value,
  });
  readonly modeText = computed(() => cancellationModeText(this.effectiveDate(), todayInLondon()));

  refund(r: CancellationResponse): number {
    return Math.abs(r.movement.amount);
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
    const policyNumber = this.policy().policyNumber;
    const mode = v.effectiveDate === todayInLondon() ? 'Immediate' : 'Scheduled';
    const confirmed = window.confirm(
      `Cancel policy ${policyNumber}?\nEffective date: ${v.effectiveDate}\nMode: ${mode}`,
    );
    if (!confirmed) return;

    this.submitting.set(true);
    this.api.cancel(policyNumber, { effectiveDate: v.effectiveDate, reason: v.reason }).subscribe({
      next: (r) => {
        this.submitting.set(false);
        this.result.set(r);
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
