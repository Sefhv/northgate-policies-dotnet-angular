import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import { ApproveQuoteRequest, CreateQuoteRequest, Quote } from '../models/api-models';

/** EP-01, EP-02, EP-03. */
@Injectable({ providedIn: 'root' })
export class QuotesApi {
  private readonly http = inject(HttpClient);

  create(body: CreateQuoteRequest): Observable<Quote> {
    return this.http.post<Quote>('/api/quotes', body);
  }

  get(id: string): Observable<Quote> {
    return this.http.get<Quote>(`/api/quotes/${encodeURIComponent(id)}`);
  }

  approve(id: string, body: ApproveQuoteRequest = {}): Observable<Quote> {
    return this.http.post<Quote>(`/api/quotes/${encodeURIComponent(id)}/approve`, body);
  }
}
