import { HttpClient } from '@angular/common/http';
import { Injectable, inject } from '@angular/core';
import { Observable } from 'rxjs';
import { BusinessType, ReviewRule } from '../models/api-models';

/** EP-09, EP-10. */
@Injectable({ providedIn: 'root' })
export class ReferenceApi {
  private readonly http = inject(HttpClient);

  businessTypes(): Observable<BusinessType[]> {
    return this.http.get<BusinessType[]>('/api/reference/business-types');
  }

  reviewRule(): Observable<ReviewRule> {
    return this.http.get<ReviewRule>('/api/review-rule');
  }
}
