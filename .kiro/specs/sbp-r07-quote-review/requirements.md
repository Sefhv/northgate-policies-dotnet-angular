# Requirements Document

> User story spec (sbp-r07-quote-review)
> Status: Implemented — Priority 2
> Depends on: sbp-00-foundation, sbp-r01-quote; affects sbp-r02-issue

## Introduction

**R07 — Review of quotes.** Some quotes should be reviewed by a person before a policy can be issued. You decide which quotes, and why. Define the rule, make it visible to the agent, and explain in your specification how the rule can be changed.

This spec owns the Review_Rule referenced by the foundation Glossary, endpoints EP-03 and EP-10, and the approval of quotes. It applies decision 2 of `prueba/especificacion/00-review-decisions.md`.

## The rule

**What.** A Quote requires review when either condition holds, with strict "greater than" comparisons (a value equal to a threshold does not trigger review):

- **General:** Insured_Value > `GeneralThreshold` (default 1,000,000.00).
- **High risk:** Business_Type ∈ `HighRiskBusinessTypes` (default Restaurant, Workshop) AND Insured_Value > `HighRiskThreshold` (default 250,000.00).

If `HighRiskBusinessTypes` is empty, only the general condition is evaluated.

**Why.** The Insured_Value measures the maximum loss on one policy; the Rate measures how likely a claim is (Workshop 4.50 is 3.75× Office 1.20). Above these values a pricing or data-entry error is expensive, so a second look is worth the delay. Trial policies are out of scope: the Quote already serves as the "try before committing" offer, with no contract.

**How to change.** Edit the `ReviewRule` section of the Policy_API `appsettings.json`:

```json
"ReviewRule": {
  "GeneralThreshold": 1000000,
  "HighRiskThreshold": 250000,
  "HighRiskBusinessTypes": ["Restaurant", "Workshop"]
}
```

Or override with environment variables: `ReviewRule__GeneralThreshold`, `ReviewRule__HighRiskThreshold`, `ReviewRule__HighRiskBusinessTypes__0`, `ReviewRule__HighRiskBusinessTypes__1`, … (one variable per array index; an index override replaces only that entry). To empty the high-risk set, set `"HighRiskBusinessTypes": []` in `appsettings.json`, or override the key `ReviewRule:HighRiskBusinessTypes` with an empty string. A restart of the Policy_API is required. No code change is needed. Invalid values stop the Policy_API at startup (R07-RULE-6).

**Decisions.**
- **Snapshot at creation:** the rule is evaluated once, when the Quote is created; the values used are stored on the Quote, so later configuration changes do not affect existing Quotes.
- **Approver may equal creator:** single agent role (foundation Assumptions); recorded as a limitation in the root `README.md`.
- **Expired quotes cannot be approved.**

## Glossary

All terms are defined in the `sbp-00-foundation` Glossary.

## Requirements

### Requirement 1: Evaluation at Quote Creation (R07-RULE)

**User Story:** As an agent, I want high-value and high-risk quotes flagged automatically when I create them, so that they get a second look before becoming contracts.

#### Acceptance Criteria

1. WHEN a Quote is created (EP-01, `sbp-r01-quote` R01-QUOTE-9), THE Policy_API SHALL evaluate both conditions of the rule against the Quote's Insured_Value and Business_Type using the configuration values loaded at startup.
2. WHEN at least one condition holds, THE Policy_API SHALL set the Quote_Status to `PendingReview`, set `requiresReview` to true, and store one `reviewReasons` entry per condition that holds, in the order general then high risk.
3. WHEN no condition holds, including an Insured_Value exactly equal to a threshold, THE Policy_API SHALL set the Quote_Status to `Approved`, set `requiresReview` to false, and store an empty `reviewReasons`.
4. THE Policy_API SHALL give each `reviewReasons` entry a `code` of `GENERAL_THRESHOLD_EXCEEDED` or `HIGH_RISK_THRESHOLD_EXCEEDED`, the `threshold` applied (2 decimals), and a plain-words `text`. These reason codes are not Error_Codes.
5. THE Policy_API SHALL store on the Quote a `reviewRuleSnapshot` holding `generalThreshold`, `highRiskThreshold`, and `highRiskBusinessTypes` as used in the evaluation, and WHEN the configuration changes after creation, SHALL keep that Quote's Quote_Status, `requiresReview`, `reviewReasons`, and `reviewRuleSnapshot` unchanged.
6. IF at startup `GeneralThreshold` or `HighRiskThreshold` is not a number or is negative, or `HighRiskBusinessTypes` contains a value that is not a seeded Business_Type (RATE-5), THEN THE Policy_API SHALL fail to start, log the invalid key and value, and serve no requests (fail fast).
7. WHERE a key of the `ReviewRule` section is not configured, THE Policy_API SHALL use its default (1,000,000; 250,000; [Restaurant, Workshop]).

### Requirement 2: Approve a Quote (R07-APPROVE)

**User Story:** As an agent, I want to approve a quote that needs review, so that it can then be issued.

#### Acceptance Criteria

1. WHEN EP-03 is called for a Quote with stored Quote_Status `PendingReview` and today (`Europe/London`) is on or before its `expiresOn` (STATUS-1..2), THE Policy_API SHALL set the Quote_Status to `Approved` and record `approvedBy` (the request Agent_Id), `approvedAtUtc` (generated by the Policy_API), the Correlation_Id (NFR1-9), and the optional `note`, in one transaction.
2. IF the `X-Agent-Id` header is invalid, THEN THE Policy_API SHALL reject the request with `AGENT_ID_REQUIRED` (NFR1-11).
3. IF `{id}` identifies no Quote, THEN THE Policy_API SHALL reject the request with `QUOTE_NOT_FOUND`.
4. IF the stored Quote_Status is `PendingReview` and today is later than `expiresOn`, THEN THE Policy_API SHALL reject the request with `QUOTE_EXPIRED`.
5. IF the stored Quote_Status is `Approved` or `Issued`, THEN THE Policy_API SHALL reject the request with `QUOTE_NOT_PENDING_REVIEW`.
6. IF `note` is present and is not a string or exceeds 500 characters after trimming, THEN THE Policy_API SHALL reject the request with `VALIDATION_FAILED` and a field-level error for `note` (NFR2-3).
7. THE Policy_API SHALL apply the checks in the order criterion 2, 3, 6, 4, 5, and IF any check rejects the request, THEN SHALL leave the Quote unchanged and return Problem_Details per NFR2-1 (CONTRACT-4). Error codes come only from NFR2-2.
8. Issuing a `PendingReview` Quote is rejected with `QUOTE_PENDING_REVIEW` by `sbp-r02-issue` (R02-ISSUE-11); this spec does not restate it.

### Requirement 3: Endpoints EP-03 and EP-10 (R07-API)

**User Story:** As a developer, I want exact payloads for approval and rule display, so that the Agent_App and Policy_API integrate without ambiguity.

#### Acceptance Criteria

1. THE Policy_API SHALL accept on EP-03 (`POST /api/quotes/{id}/approve`) an optional JSON body; an empty body is equivalent to `{}`:

   ```json
   { "note": "Checked valuation report with the customer." }
   ```

2. WHEN EP-03 succeeds, THE Policy_API SHALL respond with HTTP 200 (CONTRACT-7) and the Quote representation of R01-API-3 extended with the review fields below; EP-01 and EP-02 SHALL return the same review fields, with the three approval fields `null` until approved:

   ```json
   {
     "id": "9a1c7e20-4b3f-4d2a-8e61-0f5b2c9d7a34",
     "businessType": "Workshop",
     "insuredValue": 1200000.00,
     "annualPremium": 5940.00,
     "status": "Approved",
     "requiresReview": true,
     "reviewReasons": [
       { "code": "GENERAL_THRESHOLD_EXCEEDED", "threshold": 1000000.00,
         "text": "Insured value 1,200,000.00 is above the general review threshold of 1,000,000.00." },
       { "code": "HIGH_RISK_THRESHOLD_EXCEEDED", "threshold": 250000.00,
         "text": "Workshop is a high-risk business type and insured value 1,200,000.00 is above 250,000.00." }
     ],
     "reviewRuleSnapshot": { "generalThreshold": 1000000.00, "highRiskThreshold": 250000.00,
                             "highRiskBusinessTypes": ["Restaurant", "Workshop"] },
     "approvedBy": "agent-017",
     "approvedAtUtc": "2026-04-08T09:15:42Z",
     "approvalNote": "Checked valuation report with the customer."
   }
   ```

3. WHEN EP-10 (`GET /api/review-rule`) is called, THE Policy_API SHALL respond with HTTP 200 and the configuration currently loaded:

   ```json
   { "generalThreshold": 1000000.00, "highRiskThreshold": 250000.00,
     "highRiskBusinessTypes": ["Restaurant", "Workshop"] }
   ```

### Requirement 4: Review Visibility and Approval (R07-UI)

**User Story:** As an agent, I want to see why a quote needs review and approve it from the quote screen, so that the rule is never a hidden block.

#### Acceptance Criteria

1. WHEN a Quote is displayed, THE Agent_App SHALL show "Requires review: yes" or "Requires review: no" from `requiresReview`, and each `reviewReasons` entry's `text`, which names the condition and the threshold applied.
2. WHERE the Quote_Status is `PendingReview`, THE Agent_App SHALL show an "Approve" action with an optional note field (max 500 characters) that calls EP-03, and SHALL hide the action for any other status.
3. WHEN EP-03 returns 200, THE Agent_App SHALL show status `Approved`, `approvedBy`, and `approvedAtUtc` in `Europe/London` time, without a page reload; WHEN it returns Problem_Details, THE Agent_App SHALL display it per NFR2-5.
4. WHEN the quote form opens, THE Agent_App SHALL load EP-10 and show the current rule in plain words (e.g. "Review needed above 1,000,000.00, or above 250,000.00 for Restaurant, Workshop"), with no hard-coded values (CONTRACT-5).

## Test cases

Defaults apply unless stated. Quotes created 2026-04-07 (expiresOn 2026-05-07).

| ID | Criteria | Input / setup | Expected |
|---|---|---|---|
| TC-R07-01 | RULE-3 | Office, 1,000,000.00 | `Approved`, `requiresReview` false (equal is not greater) |
| TC-R07-02 | RULE-2, 4 | Office, 1,000,000.01 | `PendingReview`, one reason `GENERAL_THRESHOLD_EXCEEDED`, threshold 1,000,000.00 |
| TC-R07-03 | RULE-3 | Restaurant, 250,000.00 | `Approved` |
| TC-R07-04 | RULE-2, 4 | Restaurant, 250,000.01 | `PendingReview`, one reason `HIGH_RISK_THRESHOLD_EXCEEDED`, threshold 250,000.00 |
| TC-R07-05 | RULE-2, 4 | Workshop, 1,200,000.00 | `PendingReview`, two reasons in order general, high risk |
| TC-R07-06 | RULE-1, 7 | `HighRiskBusinessTypes: []`; Workshop, 900,000.00 | `Approved`; Office 1,000,000.01 still `PendingReview` |
| TC-R07-07 | RULE-5 | Create TC-02 quote; restart with `GeneralThreshold` 2,000,000; GET EP-02 | Still `PendingReview`, snapshot 1,000,000.00 |
| TC-R07-08 | RULE-6 | `HighRiskThreshold: -1` or `HighRiskBusinessTypes: ["Bakery"]` | Policy_API fails to start, logs key |
| TC-R07-09 | APPROVE-1 | TC-02 quote, today 2026-05-07, note "ok" | 200, `Approved`, `approvedBy`, `approvedAtUtc`, Correlation_Id stored |
| TC-R07-10 | APPROVE-4 | TC-02 quote, today 2026-05-08 | 409 `QUOTE_EXPIRED`, Quote unchanged |
| TC-R07-11 | APPROVE-5 | Quote already `Approved` | 409 `QUOTE_NOT_PENDING_REVIEW` |
| TC-R07-12 | APPROVE-2, 3, 6 | No `X-Agent-Id`; unknown id; note of 501 chars | 400 `AGENT_ID_REQUIRED`; 404 `QUOTE_NOT_FOUND`; 400 `VALIDATION_FAILED` on `note` |
| TC-R07-13 | API-3, UI-4 | GET EP-10 with defaults | 200 body as in R07-API-3; form shows rule text |
