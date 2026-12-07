// Mirrors of the Policy_API JSON contracts (CONTRACT-1). Dates are "YYYY-MM-DD" strings,
// timestamps are ISO 8601 UTC strings, money is a JSON number with 2 decimals.

export type QuoteStatus = 'PendingReview' | 'Approved' | 'Expired' | 'Issued';
export type PolicyStatus = 'Active' | 'Cancelled' | 'Expired';
export type MovementType = 'Issue' | 'Endorsement' | 'Cancellation';

export interface BusinessType {
  code: string;
  name: string;
  ratePerThousand: number;
}

export interface ReviewRule {
  generalThreshold: number;
  highRiskThreshold: number;
  highRiskBusinessTypes: string[];
}

export interface ReviewReason {
  code: string;
  threshold: number;
  text: string;
}

// EP-01 request
export interface CreateQuoteRequest {
  businessName: string;
  businessType: string;
  insuredValue: number | null;
  startDate: string;
}

// EP-03 request
export interface ApproveQuoteRequest {
  note?: string;
}

// EP-01, EP-02, EP-03 response (R01-API-3, R07-API-2)
export interface Quote {
  id: string;
  businessName: string;
  businessType: string;
  insuredValue: number;
  annualPremium: number;
  startDate: string;
  termEndDate: string;
  createdOn: string;
  expiresOn: string;
  issueBy: string;
  status: QuoteStatus;
  requiresReview: boolean;
  reviewReasons: ReviewReason[];
  reviewRuleSnapshot: ReviewRule;
  approvedBy: string | null;
  approvedAtUtc: string | null;
  approvalNote: string | null;
  policyNumber: string | null;
}

export interface PremiumMovement {
  type: MovementType;
  effectiveDate: string;
  amount: number;
  reason: string;
  agentId: string;
  createdAtUtc: string;
  correlationId: string;
}

export interface PolicyVersion {
  versionNumber: number;
  effectiveDate: string;
  insuredValue: number;
  annualPremium: number;
  createdAtUtc: string;
  agentId: string;
  correlationId: string;
}

// EP-04 request/response (R02-API)
export interface IssuePolicyRequest {
  quoteId: string;
}

export interface IssuePolicyResponse {
  policyNumber: string;
  quoteId: string;
  businessName: string;
  businessType: string;
  insuredValue: number;
  annualPremium: number;
  termStart: string;
  termEnd: string;
  status: PolicyStatus;
  premiumInForce: number;
  issueMovement: PremiumMovement;
}

// EP-05 (R03-API)
export interface EndorsementRequest {
  insuredValue: number | null;
  effectiveDate: string;
  reason: string;
}

export interface EndorsementResponse {
  version: PolicyVersion;
  movement: PremiumMovement;
  premiumInForce: number;
}

// EP-06 (R04-API)
export interface CancellationRequest {
  effectiveDate: string;
  reason: string;
}

export interface CancellationResponse {
  policyNumber: string;
  status: PolicyStatus;
  cancellationEffectiveDate: string;
  cancellationScheduled: boolean;
  movement: PremiumMovement;
  premiumInForce: number;
}

// EP-07 (R05-API)
export interface PolicyHistory {
  policyNumber: string;
  businessName: string;
  businessType: string;
  termStart: string;
  termEnd: string;
  status: PolicyStatus;
  cancellationScheduled: boolean;
  cancellationEffectiveDate: string | null;
  insuredValue: number;
  annualPremium: number;
  premiumInForce: number;
  versions: PolicyVersion[];
  movements: PremiumMovement[];
}

// EP-08 (R06-API)
export interface PolicySearchItem {
  policyNumber: string;
  businessName: string;
  businessType: string;
  insuredValue: number;
  annualPremium: number;
  status: PolicyStatus;
  termStart: string;
  termEnd: string;
}

export interface PolicySearchParams {
  query?: string;
  status?: PolicyStatus;
  page?: number;
  pageSize?: number;
}

export interface Page<T> {
  items: T[];
  page: number;
  pageSize: number;
  totalCount: number;
  totalPages: number;
}
