import { ChangeDetectionStrategy, Component, OnInit, inject, signal } from '@angular/core';
import { NonNullableFormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { Router } from '@angular/router';
import { QuotesApi } from '../../core/api/quotes-api';
import { ReferenceApi } from '../../core/api/reference-api';
import { BusinessType } from '../../core/models/api-models';
import { ApiError, toApiError } from '../../core/models/problem-details';
import { applyFieldErrors, clearServerErrors } from '../../shared/apply-field-errors';
import { todayInLondon } from '../../shared/dates';
import { ErrorPanelComponent } from '../../shared/error-panel/error-panel.component';
import { FieldErrorComponent } from '../../shared/field-error.component';
import { describeReviewRule } from '../../shared/review-rule-text';

/** R01-UI quote form, with the current review rule (R07-UI-4). */
@Component({
  selector: 'app-quote-form-page',
  changeDetection: ChangeDetectionStrategy.Eager,
  imports: [ReactiveFormsModule, ErrorPanelComponent, FieldErrorComponent],
  template: `
    <h1>New quote</h1>

    @if (reviewRuleText(); as rule) {
      <p class="info" data-testid="review-rule">{{ rule }}</p>
    }
    <app-error-panel [error]="referenceError()" />

    <form [formGroup]="form" (ngSubmit)="submit()" novalidate class="card">
      <div class="field">
        <label for="businessName">Business name</label>
        <input id="businessName" type="text" formControlName="businessName" maxlength="200"
               aria-describedby="businessName-error" />
        <app-field-error [control]="form.controls.businessName" label="Business name" errorId="businessName-error" />
      </div>

      <div class="field">
        <label for="businessType">Business type</label>
        <select id="businessType" formControlName="businessType" aria-describedby="businessType-error">
          <option value="" disabled>Select a business type</option>
          @for (type of businessTypes(); track type.code) {
            <option [value]="type.code">{{ type.name }} ({{ type.ratePerThousand.toFixed(2) }} per 1,000)</option>
          }
        </select>
        <app-field-error [control]="form.controls.businessType" label="Business type" errorId="businessType-error" />
      </div>

      <div class="field">
        <label for="insuredValue">Insured value (EUR)</label>
        <input id="insuredValue" type="number" step="0.01" formControlName="insuredValue"
               aria-describedby="insuredValue-error" />
        <app-field-error [control]="form.controls.insuredValue" label="Insured value" errorId="insuredValue-error" />
      </div>

      <div class="field">
        <label for="startDate">Start date</label>
        <input id="startDate" type="date" formControlName="startDate" aria-describedby="startDate-error" />
        <app-field-error [control]="form.controls.startDate" label="Start date" errorId="startDate-error" />
      </div>

      <app-error-panel [error]="submitError()" [extraMessages]="unmatched()" />

      <button type="submit" [disabled]="submitting()">
        {{ submitting() ? 'Creating…' : 'Create quote' }}
      </button>
    </form>
  `,
})
export class QuoteFormPage implements OnInit {
  private readonly fb = inject(NonNullableFormBuilder);
  private readonly quotes = inject(QuotesApi);
  private readonly reference = inject(ReferenceApi);
  private readonly router = inject(Router);

  readonly businessTypes = signal<BusinessType[]>([]);
  readonly reviewRuleText = signal<string | null>(null);
  readonly referenceError = signal<ApiError | null>(null);
  readonly submitError = signal<ApiError | null>(null);
  readonly unmatched = signal<string[]>([]);
  readonly submitting = signal(false);

  readonly form = this.fb.group({
    businessName: ['', [Validators.required, Validators.maxLength(200)]],
    businessType: ['', Validators.required],
    insuredValue: this.fb.control<number | null>(null, Validators.required),
    startDate: [todayInLondon(), Validators.required],
  });

  ngOnInit(): void {
    this.reference.businessTypes().subscribe({
      next: (types) => this.businessTypes.set(types),
      error: (e: unknown) => this.referenceError.set(toApiError(e)),
    });
    this.reference.reviewRule().subscribe({
      next: (rule) => this.reviewRuleText.set(describeReviewRule(rule)),
      error: (e: unknown) => this.referenceError.set(toApiError(e)),
    });
  }

  submit(): void {
    if (this.submitting()) return;
    clearServerErrors(this.form);
    this.submitError.set(null);
    this.unmatched.set([]);
    if (this.form.invalid) {
      this.form.markAllAsTouched();
      return;
    }
    const v = this.form.getRawValue();
    this.submitting.set(true);
    this.quotes
      .create({
        businessName: v.businessName,
        businessType: v.businessType,
        insuredValue: v.insuredValue,
        startDate: v.startDate,
      })
      .subscribe({
        next: (quote) => {
          this.submitting.set(false);
          void this.router.navigate(['/quotes', quote.id]);
        },
        error: (e: unknown) => {
          this.submitting.set(false);
          const error = toApiError(e);
          if (error.kind === 'problem') this.unmatched.set(applyFieldErrors(this.form, error.problem));
          this.submitError.set(error);
        },
      });
  }
}
