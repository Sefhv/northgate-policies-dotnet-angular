# Requirements Document

> User story spec (sbp-r05-history)
> Status: Implemented — Priority 1
> Depends on: sbp-00-foundation, sbp-r02-issue, sbp-r03-endorsement, sbp-r04-cancellation

## Introduction

> **R05 — History.** An agent opens a policy and sees its versions and its premium movements (type, date, and amount), together with the premium currently in force.

This spec defines the read-only policy view and owns endpoint `EP-07`. Shared rules (statuses, rounding, movement ordering, traceability, errors, contract conventions) live only in `sbp-00-foundation` and are cited here by stable ID.

## Scope

**In scope:** reading one Policy by policy number through `EP-07`; the header, versions, movements, and Premium_In_Force; the policy page in the Agent_App.

**Out of scope:** editing or deleting versions or movements (`NFR1-3`); export, printing, and audit reports; the endorsement and cancellation behaviour itself (owned by `sbp-r03-endorsement` and `sbp-r04-cancellation`).

## Glossary

All terms are defined in the `sbp-00-foundation` Glossary.

## Requirements

### Requirement 1: Policy History (R05-HISTORY)

**User Story:** As an agent, I want to open a policy and see its versions, its premium movements, and the premium in force, so that I can explain every change to its price.

#### Acceptance Criteria

1. WHEN an agent requests a Policy by policy number, THE Policy_API SHALL return a header with `policyNumber`, `businessName`, `businessType`, `termStart`, `termEnd`, `status`, `cancellationScheduled`, `cancellationEffectiveDate`, `insuredValue`, `annualPremium`, and `premiumInForce`.
2. THE Policy_API SHALL derive `status` per `STATUS-4` against today at request time, SHALL set `cancellationScheduled` to `true` only in the case of `STATUS-5` and `false` otherwise, and SHALL set `cancellationEffectiveDate` to the stored cancellation effective date, or `null` when the Policy has no cancellation.
3. THE Policy_API SHALL take the header `insuredValue` and `annualPremium` from the Policy_Version with the highest `versionNumber`.
4. THE Policy_API SHALL set `premiumInForce` to the sum of the signed amounts of all Premium_Movements of the Policy, rounded once to 2 decimal places half-up (foundation Assumptions, Rounding).
5. THE Policy_API SHALL return `versions` in ascending `versionNumber` order, numbered consecutively from 1 with no gaps, each with `versionNumber`, `effectiveDate`, `insuredValue`, `annualPremium`, `createdAtUtc`, `agentId`, and `correlationId`.
6. THE Policy_API SHALL return `movements` in the order defined by `NFR1-5`, each with `type`, `effectiveDate`, `amount`, `agentId`, `createdAtUtc`, `reason`, and `correlationId` (`NFR1-1`, `NFR1-9`).
7. THE Policy_API SHALL return each movement `amount` signed: positive for `Issue` and for an `Endorsement` that charges Additional_Premium; negative for an `Endorsement` that gives Return_Premium and for a `Cancellation` Refund.
8. THE Policy_API SHALL change no stored data when serving `EP-07`, so that two requests with no intervening write and the same today return identical response bodies.
9. IF the policy number identifies no Policy, THEN THE Policy_API SHALL reject the request with `POLICY_NOT_FOUND` (HTTP 404 per `NFR2-2`) in the format of `NFR2-1`. Error codes are taken only from `NFR2-2`.

### Requirement 2: EP-07 Get Policy (R05-API)

**User Story:** As a developer, I want the `EP-07` response fixed, so that the Agent_App renders history without guessing field names.

#### Acceptance Criteria

1. THE Policy_API SHALL serve `GET /api/policies/{policyNumber}` (`EP-07`) with HTTP 200 (`CONTRACT-7`), accepting the headers of `CONTRACT-2` and formatting values per `CONTRACT-1`.
2. THE Policy_API SHALL return the response body shown below, with field names exactly as shown.

Example: Workshop policy issued at 200,000 (900.00), endorsed to 400,000 (1,800.00) effective 2026-12-28 with 100 of 365 days remaining ((1,800.00 − 900.00) × 100/365 = 246.58), then cancelled effective 2027-02-26 with 40 days remaining (1,800.00 × 40/365 = 197.26). Today 2027-03-01, so `status` is `Cancelled`. Premium in force 900.00 + 246.58 − 197.26 = 949.32.

```json
{
  "policyNumber": "NGC-2026-000042", "businessName": "Taller Ruiz SL", "businessType": "Workshop",
  "termStart": "2026-04-07", "termEnd": "2027-04-06",
  "status": "Cancelled", "cancellationScheduled": false, "cancellationEffectiveDate": "2027-02-26",
  "insuredValue": 400000.00, "annualPremium": 1800.00, "premiumInForce": 949.32,
  "versions": [
    { "versionNumber": 1, "effectiveDate": "2026-04-07", "insuredValue": 200000.00, "annualPremium": 900.00,
      "createdAtUtc": "2026-04-01T09:00:00Z", "agentId": "agent-017", "correlationId": "3f1c9a2e-0b7d-4e55-9a41-6d2b8c0e7f13" },
    { "versionNumber": 2, "effectiveDate": "2026-12-28", "insuredValue": 400000.00, "annualPremium": 1800.00,
      "createdAtUtc": "2026-12-20T10:30:00Z", "agentId": "agent-021", "correlationId": "endorse-20261220-01" }
  ],
  "movements": [
    { "type": "Issue", "effectiveDate": "2026-04-07", "amount": 900.00, "agentId": "agent-017",
      "createdAtUtc": "2026-04-01T09:00:00Z", "reason": "Policy issued from quote 3f2b8c1e-5d4a-4e7b-9a10-2c6d8e9f0a11",
      "correlationId": "3f1c9a2e-0b7d-4e55-9a41-6d2b8c0e7f13" },
    { "type": "Endorsement", "effectiveDate": "2026-12-28", "amount": 246.58, "agentId": "agent-021",
      "createdAtUtc": "2026-12-20T10:30:00Z", "reason": "New machinery added", "correlationId": "endorse-20261220-01" },
    { "type": "Cancellation", "effectiveDate": "2027-02-26", "amount": -197.26, "agentId": "agent-017",
      "createdAtUtc": "2027-02-20T15:45:00Z", "reason": "Business closing", "correlationId": "a7e4d0c2-91b8-4f36-8c5e-2b0d6f9a1c47" }
  ]
}
```

### Requirement 3: Policy Page (R05-UI)

**User Story:** As an agent, I want one page per policy, so that I see its state, its history, and what I can do next.

#### Acceptance Criteria

1. WHEN the agent opens a policy page, THE Agent_App SHALL load it from `EP-07` (`CONTRACT-5`) and display the header fields of R05-HISTORY-1, including "Cancellation scheduled for {date}" WHILE `cancellationScheduled` is `true`, and the Premium_In_Force.
2. THE Agent_App SHALL display a versions table with version number, effective date, insured value, annual premium, agent, created time, and correlation id.
3. THE Agent_App SHALL display a movements table with type, effective date, signed amount, who (`agentId`), when (`createdAtUtc` shown in `Europe/London` local time), why (`reason`), and correlation id, in the order returned by the Policy_API.
4. THE Agent_App SHALL show the endorsement action (`sbp-r03-endorsement`) and the cancellation action (`sbp-r04-cancellation`) enabled only WHILE `status` is `Active` and `cancellationScheduled` is `false`; otherwise it SHALL show them disabled with a message naming the status or the scheduled cancellation date.
5. WHEN an endorsement or cancellation succeeds, THE Agent_App SHALL reload the page from `EP-07`.
6. IF `EP-07` returns an error, THEN THE Agent_App SHALL display it per `NFR2-5` and `NFR2-7`; for `POLICY_NOT_FOUND` it SHALL show a "policy not found" message with a link to search (`sbp-r06-search`).

## Test cases

Fixed clock (`Europe/London`). Term 2026-04-07 → 2027-04-06 (365 days) unless stated.

| ID | Criteria | Setup | Action | Expected |
|---|---|---|---|---|
| TC-R05-01 | R05-HISTORY-4, 7 | Issue 1,200.00; endorsement 1,200.00 → 1,800.00 effective 2026-12-28 (+164.38, `PRORATA-6d`); cancellation effective 2027-02-26 (1,800.00 × 40/365 = −197.26) | GET | `premiumInForce` 1,200.00 + 164.38 − 197.26 = 1,167.12 |
| TC-R05-02 | R05-HISTORY-4, 7 | Issue 1,200.00; cancellation effective 2026-10-07 (−598.36, `PRORATA-6a`) | GET | `premiumInForce` 601.64; `status` `Active`, `cancellationScheduled` true while today < 2026-10-07 |
| TC-R05-03 | R05-HISTORY-3, 5 | Two endorsements after issue | GET | versions 1, 2, 3 ascending; header values equal version 3 |
| TC-R05-04 | R05-HISTORY-6 | Movements with identical `createdAtUtc` | GET | Order per `NFR1-5` (creation sequence) |
| TC-R05-05 | R05-HISTORY-9 | No policy `NGC-2026-999999` | GET | 404 `POLICY_NOT_FOUND`, `traceId` = response `X-Correlation-Id` |
| TC-R05-06 | R05-HISTORY-2 | Active policy, no cancellation; clock 2027-04-06 then 2027-04-07 | GET twice | `Active` on 2027-04-06; `Expired` on 2027-04-07; no write performed |
| TC-R05-07 | R05-HISTORY-8 | Any policy, fixed clock | GET twice | Identical bodies; movement and version counts unchanged |
| TC-R05-08 | R05-API-2 | Scenario of the R05-API example, today 2027-03-01 | GET | Body equals the example (ignoring correlation ids) |
