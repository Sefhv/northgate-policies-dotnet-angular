# Requirements Document

> User story spec (sbp-r02-issue)
> Status: Implemented — Priority 1
> Depends on: sbp-00-foundation, sbp-r01-quote, sbp-r07-quote-review

## Introduction

> **R02 — Issue.** An agent issues a policy from a valid quote. The policy takes the premium of the quote. An expired quote cannot be issued. A quote becomes at most one policy.

This spec defines issuing a Policy from an existing Quote and owns endpoint `EP-04`. Shared rules (glossary, statuses, traceability, errors, contract conventions) live only in `sbp-00-foundation` and are cited here by stable ID. The issue-by limit applies decision 1 of `prueba/especificacion/00-review-decisions.md`.

## Scope

**In scope:** issuing a Policy from a Quote through `EP-04`; creating Policy_Version 1 and the `Issue` Premium_Movement; assigning the policy number; moving the Quote to `Issued`; the issue action on the quote screen.

**Out of scope:** provisional cover (cover notes / binders) and trial policies (see foundation Scope); issuing without a quote; re-pricing at issue; renewals.

## Glossary

All terms are defined in the `sbp-00-foundation` Glossary.

## Requirements

### Requirement 1: Issue Policy (R02-ISSUE)

**User Story:** As an agent, I want to issue a policy from a valid quote, so that the business is covered at exactly the price it was offered.

#### Acceptance Criteria

1. WHEN an agent submits an issue request for a Quote that passes every check in criteria 8–13, THE Policy_API SHALL create one Policy from that Quote, copying its business name, Business_Type, Insured_Value, start date, and Annual_Premium.
2. THE Policy_API SHALL set the Policy Annual_Premium equal to the Quote Annual_Premium to the cent and SHALL NOT recalculate it with the Rating_Rules (`RATE`) at issue.
3. WHEN a Policy is issued, THE Policy_API SHALL create Policy_Version 1 holding the Quote's Insured_Value and Annual_Premium, with its effective date equal to the Term start, and SHALL set the Term per the foundation Glossary (Term).
4. WHEN a Policy is issued, THE Policy_API SHALL create exactly one Premium_Movement of type `Issue` with amount equal to the Annual_Premium, effective date equal to the Term start, and the traceability fields required by `NFR1-1`, `NFR1-2`, and `NFR1-9`, so that Premium_In_Force equals the Annual_Premium.
5. THE Policy_API SHALL assign each Policy a policy number that is unique across all Policies and never reused. Design-level choice: format `NGC-YYYY-NNNNNN` (issue year, 6-digit zero-padded sequence), e.g. `NGC-2026-000042`.
6. WHEN a Policy is issued, THE Policy_API SHALL set the Quote_Status to `Issued` in the same transaction that creates the Policy, its Policy_Version 1, and its `Issue` movement; IF any part fails, THEN the whole operation SHALL fail per `NFR1-7` and `NFR2-4`.
7. THE Policy_API SHALL create at most one Policy per Quote, including when two or more issue requests for the same Quote are processed concurrently; exactly one request SHALL succeed and every other SHALL be rejected with `QUOTE_ALREADY_ISSUED` (enforced by a persistence-level uniqueness constraint on the Quote reference).
8. THE Policy_API SHALL evaluate the rejections in criteria 9–13 in that fixed order, after the `X-Agent-Id` check of `NFR1-11`, and SHALL report only the first failing check.
9. IF `quoteId` is missing, empty, or not a string, THEN THE Policy_API SHALL reject the request with `VALIDATION_FAILED` and a field-level error for `quoteId` (`NFR2-3`); IF `quoteId` identifies no Quote, THEN it SHALL reject with `QUOTE_NOT_FOUND`.
10. IF the Quote_Status is `Issued`, THEN THE Policy_API SHALL reject the request with `QUOTE_ALREADY_ISSUED`.
11. IF the Quote_Status is `PendingReview` (`sbp-r07-quote-review`), THEN THE Policy_API SHALL reject the request with `QUOTE_PENDING_REVIEW`.
12. IF today is later than the Quote expiry date (`STATUS-1`, `STATUS-2`), THEN THE Policy_API SHALL reject the request with `QUOTE_EXPIRED`; a request on the expiry date itself SHALL be accepted.
13. IF today is later than the Quote start date, THEN THE Policy_API SHALL reject the request with `QUOTE_START_DATE_PASSED` (decision 1, `STATUS-3`); a request on the start date itself SHALL be accepted.
14. IF the request is rejected for any reason, THEN THE Policy_API SHALL persist no Policy, Policy_Version, or Premium_Movement and SHALL leave the Quote_Status unchanged (`CONTRACT-4`). Error codes are taken only from `NFR2-2`.

### Requirement 2: EP-04 Issue Policy (R02-API)

**User Story:** As a developer, I want the `EP-04` payloads fixed, so that the Agent_App and Policy_API integrate without ambiguity.

#### Acceptance Criteria

1. THE Policy_API SHALL accept `POST /api/policies` (`EP-04`) with the headers of `CONTRACT-2` and a JSON body containing only `quoteId` (UUID string, format owned by `sbp-r01-quote`); the `Issue` Movement_Reason SHALL take the default of `NFR1-2`.
2. WHEN the issue succeeds, THE Policy_API SHALL respond with HTTP 201, a `Location` header `/api/policies/{policyNumber}` (`CONTRACT-3`, `CONTRACT-7`), and a body with `policyNumber`, `quoteId`, `businessName`, `businessType`, `insuredValue`, `annualPremium`, `termStart`, `termEnd`, `status`, `premiumInForce`, and `issueMovement` { `type`, `effectiveDate`, `amount`, `agentId`, `createdAtUtc`, `correlationId`, `reason` }, formatted per `CONTRACT-1`.
3. WHEN the issue succeeds, THE Policy_API SHALL return `status` as derived by `STATUS-4`, which is `Active` for a newly issued Policy, including one whose `termStart` is in the future.
4. IF the request is rejected, THEN THE Policy_API SHALL respond with Problem_Details per `NFR2-1`, using the Error_Code and HTTP status mapped in `NFR2-2`.

Request:

```json
{ "quoteId": "3f2b8c1e-5d4a-4e7b-9a10-2c6d8e9f0a11" }
```

Response `201 Created`, `Location: /api/policies/NGC-2026-000042`:

```json
{
  "policyNumber": "NGC-2026-000042",
  "quoteId": "3f2b8c1e-5d4a-4e7b-9a10-2c6d8e9f0a11",
  "businessName": "La Taberna SL",
  "businessType": "Restaurant",
  "insuredValue": 600000.00,
  "annualPremium": 2244.00,
  "termStart": "2026-05-01",
  "termEnd": "2027-04-30",
  "status": "Active",
  "premiumInForce": 2244.00,
  "issueMovement": {
    "type": "Issue",
    "effectiveDate": "2026-05-01",
    "amount": 2244.00,
    "agentId": "agent-017",
    "createdAtUtc": "2026-05-01T08:15:30Z",
    "correlationId": "c0a8012e-7d1f-4a5b-9e3c-2f6b8d4a1e90",
    "reason": "Policy issued from quote 3f2b8c1e-5d4a-4e7b-9a10-2c6d8e9f0a11"
  }
}
```

Rejection `409 Conflict` (`application/problem+json`):

```json
{
  "type": "https://northgate.example/errors/quote-expired",
  "title": "Quote expired",
  "status": 409,
  "detail": "Quote 3f2b8c1e-5d4a-4e7b-9a10-2c6d8e9f0a11 expired on 2026-04-30.",
  "errorCode": "QUOTE_EXPIRED",
  "traceId": "c0a8012e-7d1f-4a5b-9e3c-2f6b8d4a1e90"
}
```

### Requirement 3: Issue Action (R02-UI)

**User Story:** As an agent, I want to issue a policy from the quote screen, so that I can convert a valid offer without re-entering data.

#### Acceptance Criteria

1. THE Agent_App SHALL show an issue action on the quote screen, enabled only WHILE the Quote_Status is `Approved` and today is on or before the issue-by date; otherwise it SHALL be disabled with a message naming the Quote_Status or the passed issue-by date.
2. THE Agent_App SHALL display the Quote's issue-by date (`STATUS-3`) on the quote screen.
3. WHILE an issue request is in flight, THE Agent_App SHALL disable the issue action, so that one click sends at most one request.
4. WHEN `EP-04` returns HTTP 201, THE Agent_App SHALL navigate to the policy page at the `Location` policy number (`EP-07`, `sbp-r05-history`).
5. IF `EP-04` returns an error, THEN THE Agent_App SHALL display it per `NFR2-5` and `NFR2-7` on the quote screen; the Policy_API remains authoritative even when the action was enabled.

## Test cases

Fixed clock (`Europe/London`). Quote created 2026-04-01 (expires 2026-05-01) unless stated.

| ID | Criteria | Setup | Action | Expected |
|---|---|---|---|---|
| TC-R02-01 | R02-ISSUE-1..6, R02-API-2 | Approved quote, Restaurant 600,000, start 2026-05-01, premium 2,244.00; today 2026-04-10 | Issue | 201; Location `/api/policies/{n}`; premium 2,244.00; Version 1; one `Issue` movement 2,244.00 effective 2026-05-01; premiumInForce 2,244.00; quote `Issued` |
| TC-R02-02 | R02-ISSUE-12 | Approved, start 2026-05-20; today 2026-05-01 (= expiresOn) | Issue | 201 |
| TC-R02-03 | R02-ISSUE-12, 14 | As TC-02; today 2026-05-02 (expiresOn + 1) | Issue | 409 `QUOTE_EXPIRED`; nothing persisted |
| TC-R02-04 | R02-ISSUE-13 | Approved, start 2026-04-15; today 2026-04-15 (= startDate) | Issue | 201 |
| TC-R02-05 | R02-ISSUE-13, 14 | As TC-04; today 2026-04-16 (startDate + 1) | Issue | 409 `QUOTE_START_DATE_PASSED`; nothing persisted |
| TC-R02-06 | R02-ISSUE-11 | Quote `PendingReview` | Issue | 409 `QUOTE_PENDING_REVIEW` |
| TC-R02-07 | R02-ISSUE-10 | Quote already issued by TC-01 | Issue again | 409 `QUOTE_ALREADY_ISSUED`; still one policy |
| TC-R02-08 | R02-ISSUE-7 | Approved valid quote | Two concurrent issue requests | Exactly one 201 and one 409 `QUOTE_ALREADY_ISSUED`; exactly one Policy and one `Issue` movement |
| TC-R02-09 | R02-ISSUE-8 | Issued quote, today past expiry and start | Issue | 409 `QUOTE_ALREADY_ISSUED` (first check wins) |
