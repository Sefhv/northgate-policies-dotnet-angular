import { ChangeDetectionStrategy, Component, OnInit, inject, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { NonNullableFormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { Router, RouterLink } from '@angular/router';
import { PoliciesApi } from '../../core/api/policies-api';
import { Page, PolicySearchItem, PolicyStatus } from '../../core/models/api-models';
import { ApiError, toApiError } from '../../core/models/problem-details';
import { applyFieldErrors, clearServerErrors } from '../../shared/apply-field-errors';
import { ErrorPanelComponent } from '../../shared/error-panel/error-panel.component';
import { FieldErrorComponent } from '../../shared/field-error.component';
import { MoneyPipe } from '../../shared/money.pipe';

const PAGE_SIZE = 20;

/** R06-UI policy search page (EP-08). */
@Component({
  selector: 'app-search-page',
  changeDetection: ChangeDetectionStrategy.Eager,
  imports: [ReactiveFormsModule, RouterLink, ErrorPanelComponent, FieldErrorComponent, MoneyPipe],
  template: `
    <h1>Search policies</h1>
    <form [formGroup]="form" (ngSubmit)="search(1)" novalidate class="card search-form">
      <div class="field">
        <label for="query">Policy number or business name</label>
        <input id="query" type="search" formControlName="query" maxlength="100" aria-describedby="query-error" />
        <app-field-error [control]="form.controls.query" label="Search text" errorId="query-error" />
      </div>
      <div class="field">
        <label for="status">Status</label>
        <select id="status" formControlName="status" aria-describedby="status-error">
          <option value="">All</option>
          <option value="Active">Active</option>
          <option value="Cancelled">Cancelled</option>
          <option value="Expired">Expired</option>
        </select>
        <app-field-error [control]="form.controls.status" label="Status" errorId="status-error" />
      </div>
      <button type="submit" [disabled]="loading()">Search</button>
    </form>

    <app-error-panel [error]="error()" [extraMessages]="unmatched()" />

    @if (result(); as r) {
      @if (r.items.length === 0) {
        <p class="info">No policies match your search.</p>
      } @else {
        <div class="table-wrap card">
          <table class="clickable">
            <thead>
              <tr>
                <th scope="col">Policy number</th><th scope="col">Business name</th><th scope="col">Business type</th>
                <th scope="col" class="num">Insured value</th><th scope="col" class="num">Annual premium</th>
                <th scope="col">Status</th><th scope="col">Term</th>
              </tr>
            </thead>
            <tbody>
              @for (item of r.items; track item.policyNumber) {
                <tr (click)="open(item)">
                  <td><a [routerLink]="['/policies', item.policyNumber]">{{ item.policyNumber }}</a></td>
                  <td>{{ item.businessName }}</td><td>{{ item.businessType }}</td>
                  <td class="num">{{ item.insuredValue | money }}</td><td class="num">{{ item.annualPremium | money }}</td>
                  <td><span class="badge" [attr.data-status]="item.status">{{ item.status }}</span></td>
                  <td>{{ item.termStart }} to {{ item.termEnd }}</td>
                </tr>
              }
            </tbody>
          </table>
        </div>
      }
      <nav class="pager" aria-label="Pagination">
        <button type="button" (click)="search(r.page - 1)" [disabled]="loading() || r.page <= 1">Previous</button>
        <span>Page {{ r.page }} of {{ r.totalPages }} ({{ r.totalCount }} policies)</span>
        <button type="button" (click)="search(r.page + 1)" [disabled]="loading() || r.page >= r.totalPages">Next</button>
      </nav>
    }
  `,
})
export class SearchPage implements OnInit {
  private readonly fb = inject(NonNullableFormBuilder);
  private readonly api = inject(PoliciesApi);
  private readonly router = inject(Router);

  readonly result = signal<Page<PolicySearchItem> | null>(null);
  readonly error = signal<ApiError | null>(null);
  readonly unmatched = signal<string[]>([]);
  readonly loading = signal(false);

  readonly form = this.fb.group({
    query: ['', Validators.maxLength(100)],
    status: ['' as '' | PolicyStatus],
  });

  constructor() {
    // R06-UI-3: a new status filter always starts again from page 1.
    this.form.controls.status.valueChanges.pipe(takeUntilDestroyed()).subscribe(() => this.search(1));
  }

  ngOnInit(): void {
    this.search(1);
  }

  search(page: number): void {
    clearServerErrors(this.form);
    this.error.set(null);
    this.unmatched.set([]);
    if (this.form.invalid) {
      this.form.markAllAsTouched();
      return;
    }
    const v = this.form.getRawValue();
    this.loading.set(true);
    this.api
      .search({ query: v.query, status: v.status || undefined, page: Math.max(1, page), pageSize: PAGE_SIZE })
      .subscribe({
        next: (r) => {
          this.loading.set(false);
          this.result.set(r);
        },
        error: (e: unknown) => {
          this.loading.set(false);
          const error = toApiError(e);
          if (error.kind === 'problem') this.unmatched.set(applyFieldErrors(this.form, error.problem));
          this.error.set(error);
        },
      });
  }

  open(item: PolicySearchItem): void {
    void this.router.navigate(['/policies', item.policyNumber]);
  }
}
