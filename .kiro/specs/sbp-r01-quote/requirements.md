# Requirements Document

> User story spec (sbp-r01-quote)
> Status: Implemented — Priority 1
> Depends on: sbp-00-foundation; sbp-r07-quote-review (initial status)

## Introduction

This spec covers creating and reading a Quote, and the business-type reference data the quote form needs. Brief text of R01 (`prueba/ENUNCIADO.md`):

> **R01 — Quote.** An agent creates a quote from a business name, a business type, an insured value, and a start date. The start date is today or up to 60 days ahead. The system returns the annual premium according to the rating rules. A quote is valid for 30 days from its creation.

Shared rules (rating, statuses, traceability, errors, contract conventions, glossary, assumptions) are defined only in `sbp-00-foundation` and cited here by ID.

## Scope

- **In:** EP-01 (create quote), EP-02 (read quote), EP-09 (business types and rates); the Agent_App quote screen; start-date and business-name validation.
- **Out:** editing or deleting a quote (a new quote is created instead); the Review_Rule definition and approval (`sbp-r07-quote-review`, EP-03, EP-10); issuing (`sbp-r02-issue`, EP-04).

## Glossary

All terms are defined in the `sbp-00-foundation` Glossary.

## Requirements

### Requirement 1: Create Quote (R01-QUOTE)

**User Story:** As an agent, I want to create a quote from a business name, business type, insured value and start date, so that I get a consistent annual premium and know until when it can be issued.

#### Acceptance Criteria

1. WHEN EP-01 receives a valid request, THE Policy_API SHALL create one Quote and compute its `annualPremium` per `RATE-1..9`.
2. IF `businessName` is missing, or is empty or whitespace-only after trimming, THEN THE Policy_API SHALL reject the request with `BUSINESS_NAME_REQUIRED`; IF it is longer than 200 characters after trimming, THEN it SHALL reject it with `VALIDATION_FAILED`. THE Policy_API SHALL store the trimmed value.
3. THE Policy_API SHALL validate `businessType` per `RATE-7` and `insuredValue` per `RATE-6` and `RATE-8`.
4. IF `startDate` is missing or is not a valid `YYYY-MM-DD` date, THEN THE Policy_API SHALL reject the request with `VALIDATION_FAILED`.
5. IF `startDate` is earlier than today or later than today + 60 calendar days, THEN THE Policy_API SHALL reject the request with `START_DATE_OUT_OF_RANGE`. Today and today + 60 SHALL be accepted ("today" per the foundation Assumptions).
6. WHEN more than one field fails, THE Policy_API SHALL report all of them per `NFR2-3`.
7. WHEN a Quote is created, THE Policy_API SHALL set `createdOn` and `expiresOn` per `STATUS-1` and `issueBy` per `STATUS-3`.
8. WHEN a Quote is created, THE Policy_API SHALL set `termEndDate` from `startDate` per the Term definition in the foundation Glossary and Assumptions (example: start 2026-04-07 → end 2027-04-06).
9. WHEN a Quote is created, THE Policy_API SHALL evaluate the Review_Rule owned by `sbp-r07-quote-review` and set `status` to `PendingReview` with `requiresReview` true and one entry in `reviewReasons` per matching condition, or to `Approved` with `requiresReview` false and an empty `reviewReasons`.
10. IF any criterion of this requirement, `RATE-6..8` or `NFR1-11` rejects the request, THEN THE Policy_API SHALL persist no Quote and return a Problem_Details response per `NFR2-1` (`CONTRACT-4`).
11. THE Policy_API SHALL require and record the creating Agent_Id per `NFR1-11` and the Correlation_Id per `NFR1-8..9`.

### Requirement 2: Endpoints EP-01, EP-02, EP-09 (R01-API)

**User Story:** As a developer, I want exact payloads for the quote endpoints, so that the Agent_App and Policy_API integrate without ambiguity.

#### Acceptance Criteria

1. THE Policy_API SHALL accept on EP-01 (`POST /api/quotes`, headers per `CONTRACT-2`) a JSON body with exactly the camelCase fields below; formats follow `CONTRACT-1`.

   ```json
   { "businessName": "Casa Lola", "businessType": "Restaurant", "insuredValue": 600000.00, "startDate": "2026-04-07" }
   ```

2. WHEN EP-01 succeeds, THE Policy_API SHALL respond with HTTP 201, a `Location: /api/quotes/{id}` header (`CONTRACT-3`) and the Quote representation in the body.
3. THE Policy_API SHALL use this Quote representation for EP-01 and EP-02. `id` is a UUID. `reviewReasons`, `reviewRuleSnapshot` and the approval fields (`approvedBy`, `approvedAtUtc`, `approvalNote`) are defined by `sbp-r07-quote-review` (R07-API-2); `policyNumber` is `null` until issued by `sbp-r02-issue`:

   ```json
   {
     "id": "3f2b8c1e-5d4a-4e7b-9a10-2c6d8e9f0a11",
     "businessName": "Casa Lola",
     "businessType": "Restaurant",
     "insuredValue": 600000.00,
     "annualPremium": 2244.00,
     "startDate": "2026-04-07",
     "termEndDate": "2027-04-06",
     "createdOn": "2026-04-07",
     "expiresOn": "2026-05-07",
     "issueBy": "2026-04-07",
     "status": "PendingReview",
     "requiresReview": true,
     "reviewReasons": [
       { "code": "HIGH_RISK_THRESHOLD_EXCEEDED", "threshold": 250000.00,
         "text": "Restaurant is a high-risk business type and insured value 600,000.00 is above 250,000.00." }
     ],
     "reviewRuleSnapshot": { "generalThreshold": 1000000.00, "highRiskThreshold": 250000.00,
                             "highRiskBusinessTypes": ["Restaurant", "Workshop"] },
     "approvedBy": null,
     "approvedAtUtc": null,
     "approvalNote": null,
     "policyNumber": null
   }
   ```

4. WHEN EP-02 (`GET /api/quotes/{id}`) finds the Quote, THE Policy_API SHALL respond with HTTP 200 and the representation in criterion 3, with `status` evaluated against today at the time of the request, including the derived `Expired` per `STATUS-2`.
5. IF EP-02 finds no Quote for `{id}`, including an `{id}` that is not a valid identifier, THEN THE Policy_API SHALL respond with HTTP 404 and `QUOTE_NOT_FOUND`.
6. WHEN EP-09 (`GET /api/reference/business-types`) is called, THE Policy_API SHALL respond with HTTP 200 and the seeded Business_Types and Rates (`RATE-5`), where `code` is the value sent as `businessType` (per `CONTRACT-1`) and `name` is the display label:

   ```json
   [
     { "code": "Office", "name": "Office", "ratePerThousand": 1.20 },
     { "code": "Retail shop", "name": "Retail shop", "ratePerThousand": 2.10 },
     { "code": "Restaurant", "name": "Restaurant", "ratePerThousand": 3.40 },
     { "code": "Workshop", "name": "Workshop", "ratePerThousand": 4.50 }
   ]
   ```

### Requirement 3: Agent_App Quote Screen (R01-UI)

**User Story:** As an agent, I want a quote form that shows the price and its validity, so that I can tell the customer the premium and until when it can be issued.

#### Acceptance Criteria

1. WHEN the quote screen opens, THE Agent_App SHALL load the business types and rates from EP-09 and SHALL contain no hard-coded business types or rates (`CONTRACT-5`).
2. THE Agent_App SHALL provide inputs for business name, business type (selected from the EP-09 list), insured value and start date, and SHALL submit them to EP-01.
3. WHEN EP-01 returns 201, THE Agent_App SHALL display the annual premium, the expiry date, the issue-by date, the status, and, when `requiresReview` is true, every entry of `reviewReasons`.
4. WHEN EP-01 returns a Problem_Details response, THE Agent_App SHALL display it per `NFR2-5` and `NFR2-6` and per `NFR2-7` when no Problem_Details is returned, keeping the entered values.

## Test cases

Fixed clock: today = 2026-04-07 (`Europe/London`). Unless stated, startDate = 2026-04-07 and businessName = "Casa Lola".

| # | Input | Expected |
|---|---|---|
| T1 | Restaurant, 600,000.00 | 201; annualPremium 2,244.00 (`RATE-2`) |
| T2 | Workshop, 500,000.00 | 201; annualPremium 2,250.00 (no loading) |
| T3 | Office, 100,000.00 | 201; annualPremium 150.00 (minimum, `RATE-3`) |
| T4 | Office, 10,000.00 | 201; annualPremium 150.00 |
| T5 | Workshop, 2,000,000.00 | 201; annualPremium 9,900.00 |
| T6 | Office, 9,999.99 | 422 `INSURED_VALUE_OUT_OF_RANGE`; no Quote persisted |
| T7 | Office, 2,000,000.01 | 422 `INSURED_VALUE_OUT_OF_RANGE`; no Quote persisted |
| T8 | startDate 2026-04-07 (today) | 201; createdOn 2026-04-07, expiresOn 2026-05-07, issueBy 2026-04-07, termEndDate 2027-04-06 |
| T9 | startDate 2026-06-06 (today + 60) | 201; issueBy 2026-05-07 (expiry is earlier) |
| T10 | startDate 2026-04-06 (today − 1) | 422 `START_DATE_OUT_OF_RANGE` |
| T11 | startDate 2026-06-07 (today + 61) | 422 `START_DATE_OUT_OF_RANGE` |
| T12 | businessName "   " | 400 `BUSINESS_NAME_REQUIRED` |
| T13 | businessName of 201 characters | 400 `VALIDATION_FAILED` |
| T14 | businessType "Garage" | 400 `BUSINESS_TYPE_INVALID` |
| T15 | blank businessName and insuredValue 5,000 | 400 `VALIDATION_FAILED` with `errors` for both fields |
| T16 | no `X-Agent-Id` header | 400 `AGENT_ID_REQUIRED`; no Quote persisted |
| T17 | GET quote from T8 with clock at 2026-05-08 | 200; status `Expired` |
| T18 | GET unknown id | 404 `QUOTE_NOT_FOUND` |
| T19 | GET EP-09 | 200; four types with rates 1.20, 2.10, 3.40, 4.50 |
