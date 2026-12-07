import { ChangeDetectionStrategy, Component, computed, effect, inject, input, signal } from '@angular/core';
import { RouterLink } from '@angular/router';
import { PoliciesApi } from '../../core/api/policies-api';
import { PolicyHistory } from '../../core/models/api-models';
import { ApiError, toApiError } from '../../core/models/problem-details';
import { ErrorPanelComponent } from '../../shared/error-panel/error-panel.component';
import { LondonTimePipe } from '../../shared/london-time.pipe';
import { MoneyPipe } from '../../shared/money.pipe';
import { CancelForm } from './cancel-form';
import { EndorseForm } from './endorse-form';

/** R05-UI policy page with the endorsement (R03-UI) and cancellation (R04-UI) forms. */
@Component({
  selector: 'app-policy-page',
  changeDetection: ChangeDetectionStrategy.Eager,
  imports: [RouterLink, ErrorPanelComponent, MoneyPipe, LondonTimePipe, EndorseForm, CancelForm],
  template: `
    <h1>Policy {{ policyNumber() }}</h1>
    <app-error-panel [error]="loadError()">
      @if (notFound()) {
        <p><a routerLink="/policies">Search policies</a></p>
      }
    </app-error-panel>

    @if (policy(); as p) {
      @if (p.cancellationScheduled) {
        <div class="banner" role="status">Cancellation scheduled for {{ p.cancellationEffectiveDate }}</div>
      }
      <section class="card">
        <dl class="details">
          <dt>Business name</dt><dd>{{ p.businessName }}</dd>
          <dt>Business type</dt><dd>{{ p.businessType }}</dd>
          <dt>Term</dt><dd>{{ p.termStart }} to {{ p.termEnd }}</dd>
          <dt>Status</dt><dd><span class="badge" [attr.data-status]="p.status">{{ p.status }}</span></dd>
          @if (p.cancellationEffectiveDate) {
            <dt>Cancellation effective</dt><dd>{{ p.cancellationEffectiveDate }}</dd>
          }
          <dt>Insured value</dt><dd>{{ p.insuredValue | money }}</dd>
          <dt>Annual premium</dt><dd>{{ p.annualPremium | money }}</dd>
          <dt>Premium in force</dt><dd class="premium">{{ p.premiumInForce | money }}</dd>
        </dl>
      </section>

      <section class="card">
        <h2>Versions</h2>
        <div class="table-wrap">
          <table>
            <thead>
              <tr>
                <th scope="col">Version</th><th scope="col">Effective date</th>
                <th scope="col" class="num">Insured value</th><th scope="col" class="num">Annual premium</th>
                <th scope="col">Agent</th><th scope="col">Created (London)</th><th scope="col">Correlation id</th>
              </tr>
            </thead>
            <tbody>
              @for (v of p.versions; track v.versionNumber) {
                <tr>
                  <td>{{ v.versionNumber }}</td><td>{{ v.effectiveDate }}</td>
                  <td class="num">{{ v.insuredValue | money }}</td><td class="num">{{ v.annualPremium | money }}</td>
                  <td>{{ v.agentId }}</td><td>{{ v.createdAtUtc | londonTime }}</td>
                  <td><code>{{ v.correlationId }}</code></td>
                </tr>
              }
            </tbody>
          </table>
        </div>
      </section>

      <section class="card">
        <h2>Premium movements</h2>
        <div class="table-wrap">
          <table>
            <thead>
              <tr>
                <th scope="col">Type</th><th scope="col">Effective date</th><th scope="col" class="num">Amount</th>
                <th scope="col">Who</th><th scope="col">When (London)</th><th scope="col">Why</th>
                <th scope="col">Correlation id</th>
              </tr>
            </thead>
            <tbody>
              @for (m of p.movements; track $index) {
                <tr>
                  <td>{{ m.type }}</td><td>{{ m.effectiveDate }}</td>
                  <td class="num" [class.negative]="m.amount < 0">{{ m.amount | money }}</td>
                  <td>{{ m.agentId }}</td><td>{{ m.createdAtUtc | londonTime }}</td><td>{{ m.reason }}</td>
                  <td><code>{{ m.correlationId }}</code></td>
                </tr>
              }
            </tbody>
          </table>
        </div>
        <p>Premium in force: <strong>{{ p.premiumInForce | money }}</strong></p>
      </section>

      <div class="grid-2">
        <app-endorse-form [policy]="p" (done)="reload()" />
        <app-cancel-form [policy]="p" (done)="reload()" />
      </div>
    }
  `,
})
export class PolicyPage {
  private readonly api = inject(PoliciesApi);

  /** Route parameter :policyNumber (component input binding). */
  readonly policyNumber = input.required<string>();

  readonly policy = signal<PolicyHistory | null>(null);
  readonly loadError = signal<ApiError | null>(null);
  readonly notFound = computed(() => {
    const e = this.loadError();
    return e?.kind === 'problem' && e.problem.errorCode === 'POLICY_NOT_FOUND';
  });

  constructor() {
    effect(() => this.load(this.policyNumber()));
  }

  reload(): void {
    this.load(this.policyNumber());
  }

  private load(policyNumber: string): void {
    this.loadError.set(null);
    this.api.get(policyNumber).subscribe({
      // Keep the previous value while reloading so the forms keep their result messages.
      next: (p) => this.policy.set(p),
      error: (e: unknown) => this.loadError.set(toApiError(e)),
    });
  }
}
