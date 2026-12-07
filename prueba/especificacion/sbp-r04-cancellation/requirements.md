# Requirements Document

> User story spec (sbp-r04-cancellation)
> Status: Implemented — Priority 1
> Depends on: sbp-00-foundation, sbp-r02-issue

## Introduction

This spec covers cancelling an issued Policy, either immediately or on a scheduled future date. Brief text of R04 (`prueba/ENUNCIADO.md`):

> **R04 — Cancellation.** An agent cancels an active policy with an effective date that is today or later and within the term. The refund of the premium in force is proportional to the days remaining, and is recorded as a premium movement. A cancelled policy cannot be endorsed.

Applies decision 4 of `prueba/especificacion/00-review-decisions.md`. Shared rules (pro-rata, statuses, traceability, errors, contract conventions, glossary, assumptions) are defined only in `sbp-00-foundation` and cited here by ID.

## Scope

- **In:** EP-06 (cancel policy); immediate cancellation (effective date = today) and scheduled cancellation (future date within the Term); the Agent_App cancel form; the scheduled-cancellation banner on the policy page.
- **Out:** a mandatory minimum notice period (the Agent_App may suggest a date but never imposes one); revoking a scheduled cancellation (future work: a compensating `CancellationReversal` movement, not defined by the brief); reinstatement; background jobs (none are needed because status is derived per `STATUS-4..5`).

## Glossary

All terms are defined in the `sbp-00-foundation` Glossary.

## Requirements

### Requirement 1: Cancel Policy (R04-CANCEL)

**User Story:** As an agent, I want to cancel an active policy today or on a future date within its term, so that the customer receives the exact proportional refund and the cancellation is traceable.

#### Acceptance Criteria

1. WHEN EP-06 receives a valid request, THE Policy_API SHALL compute the Refund per `PRORATA-1..5` and `PRORATA-7`, using the Annual_Premium of the latest Policy_Version as the base and `effectiveDate` as the effective date.
2. WHEN a cancellation is accepted, THE Policy_API SHALL, in one transaction, record one Premium_Movement of type `Cancellation` with amount equal to −Refund and effective date equal to `effectiveDate`, and SHALL store `effectiveDate` on the Policy as `cancellationEffectiveDate`.
3. THE Policy_API SHALL record the movement's Agent_Id, timestamp, Movement_Reason and Correlation_Id per `NFR1-1..2` and `NFR1-9`, and SHALL record it at request time for both immediate and scheduled cancellations.
4. WHEN a cancellation is accepted, THE Policy_API SHALL report the Policy_Status per `STATUS-4..5`: `Cancelled` when `effectiveDate` equals today; `Active` with the "cancellation scheduled" indicator when `effectiveDate` is later than today, changing to `Cancelled` once today reaches `effectiveDate` with no further request or job.
5. IF `effectiveDate` is missing or is not a valid `YYYY-MM-DD` date, THEN THE Policy_API SHALL reject the request with `VALIDATION_FAILED`; `reason` SHALL be validated per `NFR1-6`.
6. THE Policy_API SHALL evaluate rejections in this order and return only the first that applies:
   1. `AGENT_ID_REQUIRED` per `NFR1-11`, then `POLICY_NOT_FOUND` when no Policy matches `{policyNumber}`;
   2. `VALIDATION_FAILED` per criterion 5 (multiple field failures per `NFR2-3`);
   3. `POLICY_NOT_ACTIVE` when the Policy_Status per `STATUS-4` is `Cancelled` or `Expired`;
   4. `CANCELLATION_SCHEDULED` per `STATUS-6`;
   5. `EFFECTIVE_DATE_IN_PAST` per `PRORATA-8`;
   6. `EFFECTIVE_DATE_OUT_OF_TERM` per `PRORATA-9`;
   7. `EFFECTIVE_DATE_BEFORE_LATEST_VERSION` per `PRORATA-10`.
7. IF any criterion of this requirement rejects the request, THEN THE Policy_API SHALL leave the Policy, its versions, `cancellationEffectiveDate` and its Premium_Movements unchanged (`NFR1-7`, `CONTRACT-4`) and return Problem_Details per `NFR2-1` with an Error_Code from `NFR2-2`.
8. WHILE a cancellation is scheduled, THE Policy_API SHALL reject endorsements (EP-05) and further cancellations (EP-06) with `CANCELLATION_SCHEDULED` per `STATUS-6`; once the Policy is `Cancelled`, they SHALL be rejected with `POLICY_NOT_ACTIVE`.

### Requirement 2: Endpoint EP-06 (R04-API)

**User Story:** As a developer, I want the exact payloads for the cancellation endpoint, so that the Agent_App and Policy_API integrate without ambiguity.

#### Acceptance Criteria

1. THE Policy_API SHALL accept on EP-06 (`POST /api/policies/{policyNumber}/cancellation`, headers per `CONTRACT-2`) a JSON body with exactly these camelCase fields; formats follow `CONTRACT-1`:

   ```json
   { "effectiveDate": "2026-10-07", "reason": "Business closed" }
   ```

2. WHEN EP-06 succeeds, THE Policy_API SHALL respond with HTTP 200 (`CONTRACT-7`) and a body with `policyNumber`, `status`, `cancellationEffectiveDate`, `cancellationScheduled` (true when `cancellationEffectiveDate` is later than today), `movement` and `premiumInForce` (sum of all movements, Glossary Premium_In_Force). `policyNumber` format is owned by `sbp-r02-issue` (R02-ISSUE-5).
3. Immediate cancellation (today = 2026-10-07, PRORATA-6 (a)):

   ```json
   {
     "policyNumber": "NGC-2026-000123",
     "status": "Cancelled",
     "cancellationEffectiveDate": "2026-10-07",
     "cancellationScheduled": false,
     "movement": {
       "type": "Cancellation", "effectiveDate": "2026-10-07", "amount": -598.36,
       "reason": "Business closed", "agentId": "agent-01",
       "createdAtUtc": "2026-10-07T09:15:00Z", "correlationId": "c0ffee-01"
     },
     "premiumInForce": 601.64
   }
   ```

4. Scheduled cancellation (today = 2026-10-07, effective date + 7 days, 175 of 365 days remaining):

   ```json
   {
     "policyNumber": "NGC-2026-000123",
     "status": "Active",
     "cancellationEffectiveDate": "2026-10-14",
     "cancellationScheduled": true,
     "movement": {
       "type": "Cancellation", "effectiveDate": "2026-10-14", "amount": -575.34,
       "reason": "Customer request", "agentId": "agent-01",
       "createdAtUtc": "2026-10-07T09:15:00Z", "correlationId": "c0ffee-02"
     },
     "premiumInForce": 624.66
   }
   ```

### Requirement 3: Agent_App Cancel Form (R04-UI)

**User Story:** As an agent, I want a cancel form that tells me whether the cancellation is immediate or scheduled before I confirm it, so that I do not cancel cover by mistake.

#### Acceptance Criteria

1. WHEN the cancel form opens from an `Active` Policy with no scheduled cancellation, THE Agent_App SHALL show a date picker defaulting to today and a required reason input (1 to 500 characters per `NFR1-2`); it SHALL NOT enforce any minimum notice.
2. WHILE the agent edits the date, THE Agent_App SHALL state before submit "Immediate: the policy is cancelled today" when the date is today, or "Scheduled: the policy stays Active until {date}" when it is later.
3. WHEN the agent submits, THE Agent_App SHALL ask for confirmation showing the policy number, effective date and immediate/scheduled mode, and SHALL call EP-06 only after confirmation.
4. WHEN EP-06 returns 200, THE Agent_App SHALL display the refund (absolute `movement.amount`), the new `premiumInForce` and the `status`.
5. WHERE the Policy returned by EP-07 has a `cancellationEffectiveDate` later than today, THE Agent_App policy page SHALL show the banner "Cancellation scheduled for {date}" and SHALL hide the endorse and cancel actions.
6. WHEN EP-06 returns a Problem_Details response, THE Agent_App SHALL display it per `NFR2-5..7`, keeping the entered values.

## Test cases

Fixture: Policy `NGC-2026-000123`, Term 2026-04-07 → 2027-04-06, latest Policy_Version Annual_Premium 1,200.00 effective 2026-04-07, Issue movement 1,200.00. Clock fixed in `Europe/London`; reason "Business closed" unless stated.

| # | Clock (today) | Input | Expected |
|---|---|---|---|
| T1 | 2026-10-07 | effectiveDate 2026-10-07 | PRORATA-6 (a): 200; amount −598.36; status `Cancelled`; premiumInForce 601.64 |
| T2 | 2027-10-07 | leap Term 2027-04-07 → 2028-04-06; effectiveDate 2027-10-07 | PRORATA-6 (b): 200; amount −600.00 |
| T3 | 2027-04-07 | leap Term as T2; effectiveDate 2027-04-07 (start) | PRORATA-6 (c): 200; amount −1,200.00; premiumInForce 0.00 |
| T4 | 2026-10-07 | effectiveDate 2026-10-14 (+7 days) | 200; amount −575.34; status `Active`; cancellationScheduled true |
| T5 | 2026-10-13, then 2026-10-14 | EP-07 after T4 | `Active` + scheduled indicator, then `Cancelled`; no new movement |
| T6 | 2026-10-08 | EP-05 endorsement after T4 | 409 `CANCELLATION_SCHEDULED`; no change |
| T7 | 2026-10-08 | second EP-06 after T4 | 409 `CANCELLATION_SCHEDULED`; one Cancellation movement only |
| T8 | 2026-10-07 | second EP-06 after T1 | 409 `POLICY_NOT_ACTIVE` |
| T9 | 2026-10-07 | effectiveDate 2026-10-06 | 422 `EFFECTIVE_DATE_IN_PAST`; no change |
| T10 | 2026-10-07 | effectiveDate 2027-04-07 (after Term end) | 422 `EFFECTIVE_DATE_OUT_OF_TERM`; no change |
| T11 | 2026-10-07 | latest version effective 2026-11-01; effectiveDate 2026-10-20 | 422 `EFFECTIVE_DATE_BEFORE_LATEST_VERSION` |
| T12 | 2026-10-07 | reason "   " | 400 `VALIDATION_FAILED` with `errors.reason` |
| T13 | 2026-10-07 | unknown policyNumber | 404 `POLICY_NOT_FOUND` |
| T14 | 2027-04-07 | any date (Term ended) | 409 `POLICY_NOT_ACTIVE` |
