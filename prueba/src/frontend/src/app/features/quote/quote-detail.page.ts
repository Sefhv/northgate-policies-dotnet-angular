import { ChangeDetectionStrategy, Component, computed, effect, inject, input, signal } from '@angular/core';
import { NonNullableFormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { Router, RouterLink } from '@angular/router';
import { PoliciesApi } from '../../core/api/policies-api';
import { QuotesApi } from '../../core/api/quotes-api';
import { Quote } from '../../core/models/api-models';
import { ApiError, toApiError } from '../../core/models/problem-details';
import { applyFieldErrors, clearServerErrors } from '../../shared/apply-field-errors';
import { todayInLondon } from '../../shared/dates';
import { ErrorPanelComponent } from '../../shared/error-panel/error-panel.component';
import { FieldErrorComponent } from '../../shared/field-error.component';
import { LondonTimePipe } from '../../shared/london-time.pipe';
import { MoneyPipe } from '../../shared/money.pipe';

/** Quote screen: result of R01-UI-3, review and approval (R07-UI), issue action (R02-UI). */
@Component({
  selector: 'app-quote-detail-page',
  changeDetection: ChangeDetectionStrategy.Eager,
  imports: [ReactiveFormsModule, RouterLink, ErrorPanelComponent, FieldErrorComponent, MoneyPipe, LondonTimePipe],
  template: `
    <h1>Quote</h1>
    <app-error-panel [error]="loadError()">
      @if (notFound()) {
        <p><a routerLink="/quotes/new">Create a new quote</a></p>
      }
    </app-error-panel>

    @if (quote(); as q) {
      <section class="card">
        <dl class="details">
          <dt>Business name</dt><dd>{{ q.businessName }}</dd>
          <dt>Business type</dt><dd>{{ q.businessType }}</dd>
          <dt>Insured value</dt><dd>{{ q.insuredValue | money }}</dd>
          <dt>Annual premium</dt><dd class="premium" data-testid="premium">{{ q.annualPremium | money }}</dd>
          <dt>Start date</dt><dd>{{ q.startDate }}</dd>
          <dt>Term end</dt><dd>{{ q.termEndDate }}</dd>
          <dt>Created on</dt><dd>{{ q.createdOn }}</dd>
          <dt>Expires on</dt><dd>{{ q.expiresOn }}</dd>
          <dt>Issue by</dt><dd>{{ q.issueBy }}</dd>
          <dt>Status</dt><dd><span class="badge" [attr.data-status]="q.status">{{ q.status }}</span></dd>
        </dl>
      </section>

      <section class="card">
        <h2>Review</h2>
        <p data-testid="requires-review">Requires review: {{ q.requiresReview ? 'yes' : 'no' }}</p>
        @if (q.reviewReasons.length) {
          <ul>
            @for (reason of q.reviewReasons; track reason.code) {
              <li>{{ reason.text }}</li>
            }
          </ul>
        }
        @if (q.approvedBy) {
          <p>Approved by {{ q.approvedBy }} on {{ q.approvedAtUtc | londonTime }}</p>
          @if (q.approvalNote) {
            <p>Note: {{ q.approvalNote }}</p>
          }
        }

        @if (q.status === 'PendingReview') {
          <form [formGroup]="approveForm" (ngSubmit)="approve()" novalidate>
            <div class="field">
              <label for="note">Approval note (optional)</label>
              <textarea id="note" formControlName="note" maxlength="500" rows="2"
                        aria-describedby="note-error"></textarea>
              <app-field-error [control]="approveForm.controls.note" label="Note" errorId="note-error" />
            </div>
            <app-error-panel [error]="approveError()" [extraMessages]="approveUnmatched()" />
            <button type="submit" [disabled]="approving()">{{ approving() ? 'Approving…' : 'Approve' }}</button>
          </form>
        }
      </section>

      <section class="card">
        <h2>Issue policy</h2>
        @if (q.policyNumber) {
          <p>Issued as policy <a [routerLink]="['/policies', q.policyNumber]">{{ q.policyNumber }}</a>.</p>
        } @else {
          <button type="button" (click)="issue()" [disabled]="!canIssue() || issuing()" data-testid="issue">
            {{ issuing() ? 'Issuing…' : 'Issue policy' }}
          </button>
          @if (issueBlockedReason(); as reason) {
            <p class="muted">{{ reason }}</p>
          }
          <app-error-panel [error]="issueError()" />
        }
      </section>
    }
  `,
})
export class QuoteDetailPage {
  private readonly quotes = inject(QuotesApi);
  private readonly policies = inject(PoliciesApi);
  private readonly router = inject(Router);
  private readonly fb = inject(NonNullableFormBuilder);

  /** Route parameter :id (component input binding). */
  readonly id = input.required<string>();

  readonly quote = signal<Quote | null>(null);
  readonly loadError = signal<ApiError | null>(null);
  readonly approveError = signal<ApiError | null>(null);
  readonly approveUnmatched = signal<string[]>([]);
  readonly issueError = signal<ApiError | null>(null);
  readonly approving = signal(false);
  readonly issuing = signal(false);

  readonly approveForm = this.fb.group({ note: ['', Validators.maxLength(500)] });

  readonly notFound = computed(() => {
    const e = this.loadError();
    return e?.kind === 'problem' && e.problem.errorCode === 'QUOTE_NOT_FOUND';
  });

  readonly canIssue = computed(() => {
    const q = this.quote();
    return !!q && q.status === 'Approved' && todayInLondon() <= q.issueBy;
  });

  readonly issueBlockedReason = computed(() => {
    const q = this.quote();
    if (!q || this.canIssue()) return null;
    if (q.status === 'PendingReview') return 'Quote is PendingReview: approve it before issuing.';
    if (q.status !== 'Approved') return `Quote is ${q.status}: it cannot be issued.`;
    return `The issue-by date ${q.issueBy} has passed: create a new quote.`;
  });

  constructor() {
    effect(() => this.load(this.id()));
  }

  private load(id: string): void {
    this.loadError.set(null);
    this.quotes.get(id).subscribe({
      next: (q) => this.quote.set(q),
      error: (e: unknown) => this.loadError.set(toApiError(e)),
    });
  }

  approve(): void {
    const q = this.quote();
    if (!q || this.approving()) return;
    clearServerErrors(this.approveForm);
    this.approveError.set(null);
    this.approveUnmatched.set([]);
    if (this.approveForm.invalid) {
      this.approveForm.markAllAsTouched();
      return;
    }
    const note = this.approveForm.controls.note.value.trim();
    this.approving.set(true);
    this.quotes.approve(q.id, note ? { note } : {}).subscribe({
      next: (updated) => {
        this.approving.set(false);
        this.quote.set(updated);
      },
      error: (e: unknown) => {
        this.approving.set(false);
        const error = toApiError(e);
        if (error.kind === 'problem') {
          this.approveUnmatched.set(applyFieldErrors(this.approveForm, error.problem));
        }
        this.approveError.set(error);
      },
    });
  }

  issue(): void {
    const q = this.quote();
    if (!q || this.issuing() || !this.canIssue()) return;
    this.issueError.set(null);
    this.issuing.set(true);
    this.policies.issue(q.id).subscribe({
      next: (policy) => {
        this.issuing.set(false);
        void this.router.navigate(['/policies', policy.policyNumber]);
      },
      error: (e: unknown) => {
        this.issuing.set(false);
        this.issueError.set(toApiError(e));
      },
    });
  }
}
