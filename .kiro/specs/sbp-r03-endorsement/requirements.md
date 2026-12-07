# Requirements Document

> User story spec (sbp-r03-endorsement)
> Status: Implemented — Priority 1
> Depends on: sbp-00-foundation, sbp-r02-issue

## Introduction

From `prueba/ENUNCIADO.md`:

> **R03 — Endorsement.** An agent changes the insured value of an active policy with an effective date that is today or later and within the term. The new annual premium is calculated with the rating rules. The additional premium (or the return premium, if the premium goes down) for the rest of the term is proportional to the days remaining, and is recorded as a premium movement.

Terms (Policy_Version, Additional_Premium, Return_Premium, Premium_In_Force, …) are defined in the `sbp-00-foundation` Glossary. Shared rules are cited by ID and not restated here.

## Scope

- In scope: changing the Insured_Value of an `Active` policy through EP-05, and the endorsement form on the policy page.
- The Business_Type, Term, business name, and start date of the policy do not change. The new Annual_Premium is always rated with the policy's existing Business_Type; the request carries no Business_Type.
- Out of scope: any other policy change, premium preview before submission, and endorsing a policy with a scheduled cancellation (rejected per `STATUS-6`).

## Glossary

All terms are defined in the `sbp-00-foundation` Glossary.

## Requirements

### Requirement 1: Endorse insured value (R03-ENDORSE)

**User Story:** As an agent, I want to change the insured value of an active policy from a given date, so that the premium is adjusted exactly for the rest of the term.

#### Acceptance Criteria

1. WHEN a valid endorsement is submitted, THE Policy_API SHALL compute the new Annual_Premium per `RATE` using the new Insured_Value and the policy's Business_Type.
2. THE Policy_API SHALL compute the adjustment per `PRORATA-1..4` as (new Annual_Premium − Annual_Premium of the latest Policy_Version) × days remaining ÷ total days in Term, rounded once.
3. IF the adjustment is greater than 0.00, THEN THE Policy_API SHALL record it as an Additional_Premium (positive amount); IF it is less than 0.00, THEN as a Return_Premium (negative amount); IF it equals 0.00, THEN THE Policy_API SHALL still record a movement of 0.00 and create the new Policy_Version.
4. THE Policy_API SHALL record the adjustment as one Premium_Movement of type `Endorsement` with the effective date, amount, Movement_Reason, Agent_Id, creation timestamp, and Correlation_Id per `NFR1-1`, `NFR1-2`, and `NFR1-9`.
5. THE Policy_API SHALL create Policy_Version N+1 (N = latest version number) holding the new Insured_Value, the new Annual_Premium, and the effective date, in the same transaction as the movement (`NFR1-7`).
6. THE Policy_API SHALL leave every earlier Policy_Version and Premium_Movement unchanged (`NFR1-3`, `NFR1-4`).
7. THE Policy_API SHALL require a Movement_Reason per `NFR1-6`.
8. IF a request is rejected, THEN THE Policy_API SHALL evaluate the checks in this order and return the first failing Error_Code: (a) `AGENT_ID_REQUIRED` per `NFR1-11`, then `POLICY_NOT_FOUND` when no policy has the given policy number; (b) `VALIDATION_FAILED` for missing or malformed fields (`insuredValue` per `RATE-8`, `effectiveDate` missing or not `YYYY-MM-DD`, `reason` per `NFR1-6`), reported per `NFR2-3`; (c) `POLICY_NOT_ACTIVE` when the Policy_Status is `Cancelled` or `Expired` per `STATUS-4`; (d) `CANCELLATION_SCHEDULED` per `STATUS-5..6`; (e) `INSURED_VALUE_OUT_OF_RANGE` per `RATE-6`; (f) `EFFECTIVE_DATE_IN_PAST` per `PRORATA-8`; (g) `EFFECTIVE_DATE_OUT_OF_TERM` per `PRORATA-9`; (h) `EFFECTIVE_DATE_BEFORE_LATEST_VERSION` per `PRORATA-10`.
9. WHEN a request is rejected, THE Policy_API SHALL create no Policy_Version and no Premium_Movement and SHALL leave the Policy unchanged, returning Problem_Details per `NFR2-1` with HTTP status per `NFR2-2`.

### Requirement 2: Endorsement endpoint (EP-05) (R03-API)

**User Story:** As a developer, I want the EP-05 payloads fixed, so that the Agent_App and Policy_API agree on the endorsement contract.

#### Acceptance Criteria

1. THE Policy_API SHALL accept `POST /api/policies/{policyNumber}/endorsements` (EP-05) with headers per `CONTRACT-2` and this body:

```json
{ "insuredValue": 400000.00, "effectiveDate": "2026-12-28", "reason": "Customer added new equipment" }
```

2. WHEN the endorsement succeeds, THE Policy_API SHALL respond with HTTP 201 and `Location: /api/policies/{policyNumber}` (`CONTRACT-3`, `CONTRACT-7`) and this body, formatted per `CONTRACT-1`:

```json
{
  "version": {
    "versionNumber": 2, "insuredValue": 400000.00, "annualPremium": 1800.00,
    "effectiveDate": "2026-12-28", "createdAtUtc": "2026-12-28T10:15:00Z",
    "agentId": "agent-007", "correlationId": "c0ffee-42"
  },
  "movement": {
    "type": "Endorsement", "effectiveDate": "2026-12-28", "amount": 164.38,
    "reason": "Customer added new equipment", "agentId": "agent-007",
    "createdAtUtc": "2026-12-28T10:15:00Z", "correlationId": "c0ffee-42"
  },
  "premiumInForce": 1364.38
}
```

3. THE Policy_API SHALL set `premiumInForce` to the sum of all the policy's Premium_Movements after the new movement is recorded.
4. IF the request is rejected, THEN THE Policy_API SHALL return Problem_Details, for example:

```json
{
  "type": "https://northgate.example/errors/effective-date-in-past",
  "title": "Effective date is in the past", "status": 422,
  "detail": "The effective date 2026-12-27 is earlier than today 2026-12-28.",
  "errorCode": "EFFECTIVE_DATE_IN_PAST", "traceId": "c0ffee-42"
}
```

### Requirement 3: Endorsement form (R03-UI)

**User Story:** As an agent, I want an endorsement form on the policy page, so that I can change the insured value without leaving the policy.

#### Acceptance Criteria

1. THE Agent_App SHALL show on the policy page an endorsement form with fields `insuredValue`, `effectiveDate` (default today), and `reason`, submitted to EP-05; no premium preview is required.
2. WHILE the policy is not `Active` or has a cancellation scheduled, THE Agent_App SHALL disable the form and display the reason (for example "Policy is Cancelled" or "Cancellation scheduled for 2027-01-15").
3. WHEN EP-05 returns 201, THE Agent_App SHALL refresh the policy page so the new version, movement, and Premium_In_Force are shown.
4. WHEN EP-05 returns Problem_Details, THE Agent_App SHALL display field errors per `NFR2-6` and other errors per `NFR2-5` and `NFR2-7`.

## Test cases

Term 2026-04-07 → 2027-04-06 (365 days). Workshop: 266,666.67 → 1,200.00; 400,000.00 → 1,800.00; 500,000.00 → 2,250.00 (`RATE`). Office: 100,000.00 and 110,000.00 → 150.00 (minimum premium).

| # | Given (latest version / state) | Today | Request | Expected |
|---|---|---|---|---|
| 1 | Workshop 266,666.67 (1,200.00), v1 eff. 2026-04-07 | 2026-12-28 | 400,000.00, eff. 2026-12-28 (100 days) | 201; v2 1,800.00; movement +164.38 (`PRORATA-6(d)`) |
| 2 | Workshop 400,000.00 (1,800.00) | 2026-12-28 | 266,666.67, eff. 2026-12-28 (100 days) | 201; v N+1 1,200.00; movement −164.38 (Return_Premium) |
| 3 | Office 100,000.00 (150.00) | 2026-12-28 | 110,000.00, eff. 2026-12-28 | 201; new version 150.00; movement 0.00 recorded |
| 4 | Workshop 400,000.00 (1,800.00) | 2026-04-07 | 500,000.00, eff. today = start (365 days) | 201; movement +450.00 |
| 5 | Workshop 266,666.67 (1,200.00) | 2027-04-06 | 400,000.00, eff. 2027-04-06 = term end (1 day) | 201; movement +1.64 (600 × 1/365) |
| 6 | Active policy | 2026-12-28 | eff. 2026-12-27 | 422 `EFFECTIVE_DATE_IN_PAST`; no change |
| 7 | Active policy | 2026-12-28 | eff. 2027-04-07 | 422 `EFFECTIVE_DATE_OUT_OF_TERM`; no change |
| 8 | Latest version eff. 2027-01-10 | 2026-12-28 | eff. 2027-01-05 | 422 `EFFECTIVE_DATE_BEFORE_LATEST_VERSION`; no change |
| 9 | Policy `Cancelled` | 2026-12-28 | valid body | 409 `POLICY_NOT_ACTIVE`; no change; form disabled |
| 10 | Cancellation scheduled for 2027-01-15 | 2026-12-28 | valid body | 409 `CANCELLATION_SCHEDULED`; no change; form disabled |
| 11 | Active policy | 2026-12-28 | 9,999.99, eff. 2026-12-28 | 422 `INSURED_VALUE_OUT_OF_RANGE`; no change |
| 12 | Active policy | 2026-12-28 | reason "   " | 400 `VALIDATION_FAILED`, `errors.reason` |
| 13 | Unknown policy number, also invalid body | 2026-12-28 | any | 404 `POLICY_NOT_FOUND` (first in order) |
| 14 | Cancelled policy, eff. in past | 2026-12-28 | eff. 2026-12-01 | 409 `POLICY_NOT_ACTIVE` (state checked before dates) |
