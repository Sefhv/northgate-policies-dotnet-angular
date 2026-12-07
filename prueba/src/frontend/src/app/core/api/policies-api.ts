import { HttpClient, HttpParams } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import {
  CancellationRequest,
  CancellationResponse,
  EndorsementRequest,
  EndorsementResponse,
  IssuePolicyResponse,
  Page,
  PolicyHistory,
  PolicySearchItem,
  PolicySearchParams,
} from '../models/api-models';

/** EP-04 … EP-08. */
@Injectable({ providedIn: 'root' })
export class PoliciesApi {
  private readonly http = inject(HttpClient);

  issue(quoteId: string): Observable<IssuePolicyResponse> {
    return this.http.post<IssuePolicyResponse>('/api/policies', { quoteId });
  }

  endorse(policyNumber: string, body: EndorsementRequest): Observable<EndorsementResponse> {
    return this.http.post<EndorsementResponse>(
      `/api/policies/${encodeURIComponent(policyNumber)}/endorsements`,
      body,
    );
  }

  cancel(policyNumber: string, body: CancellationRequest): Observable<CancellationResponse> {
    return this.http.post<CancellationResponse>(
      `/api/policies/${encodeURIComponent(policyNumber)}/cancellation`,
      body,
    );
  }

  get(policyNumber: string): Observable<PolicyHistory> {
    return this.http.get<PolicyHistory>(`/api/policies/${encodeURIComponent(policyNumber)}`);
  }

  search(params: PolicySearchParams): Observable<Page<PolicySearchItem>> {
    let httpParams = new HttpParams();
    const query = params.query?.trim();
    if (query) httpParams = httpParams.set('query', query);
    if (params.status) httpParams = httpParams.set('status', params.status);
    if (params.page) httpParams = httpParams.set('page', params.page);
    if (params.pageSize) httpParams = httpParams.set('pageSize', params.pageSize);
    return this.http.get<Page<PolicySearchItem>>('/api/policies', { params: httpParams });
  }
}
