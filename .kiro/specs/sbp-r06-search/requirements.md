# Requirements Document

> User story spec (sbp-r06-search)
> Status: Implemented — Priority 2
> Depends on: sbp-00-foundation, sbp-r02-issue, sbp-r04-cancellation, sbp-r05-history

## Introduction

> **R06 — Search.** An agent searches policies by policy number or business name and filters them by status (active, cancelled, expired). Results are paginated.

This spec defines policy search and owns endpoint `EP-08`. Shared rules (statuses, pagination defaults, errors, contract conventions) live only in `sbp-00-foundation` and are cited here by stable ID.

## Scope

**In scope:** searching Policies by text and Policy_Status through `EP-08`; ordering and pagination; the search page in the Agent_App.

**Out of scope:** searching Quotes; full-text or fuzzy matching; filters other than status (dates, business type, amounts); sorting chosen by the agent; export.

## Glossary

All terms are defined in the `sbp-00-foundation` Glossary.

## Requirements

### Requirement 1: Search Policies (R06-SEARCH)

**User Story:** As an agent, I want to find policies by number or business name and filter them by status, so that I can open the right policy quickly.

#### Acceptance Criteria

1. WHEN an agent searches with a `query`, THE Policy_API SHALL trim it and return the Policies whose policy number or business name contains the trimmed `query` as a case-insensitive substring.
2. WHEN the trimmed `query` is empty or absent, THE Policy_API SHALL apply no text filter.
3. WHEN a `status` of `Active`, `Cancelled`, or `Expired` is supplied, THE Policy_API SHALL return only the Policies whose Policy_Status, derived per `STATUS-4` and `STATUS-5`, equals it; a Policy with a scheduled cancellation SHALL match `Active` only.
4. THE Policy_API SHALL evaluate the status filter against today (foundation Assumptions, "Today") at the moment of the request, so that a Policy whose Term end or cancellation effective date has passed matches `Expired` or `Cancelled` on the next request without any write. The technique for doing so is left to design.
5. WHEN both `query` and `status` are supplied, THE Policy_API SHALL return only the Policies that satisfy both (AND).
6. THE Policy_API SHALL order results by issue date (the `createdAtUtc` of the `Issue` movement) descending, then by policy number ascending.
7. WHEN `page` or `pageSize` is absent, THE Policy_API SHALL apply the pagination defaults of the foundation Assumptions (page 1, size 20).
8. IF `pageSize` is greater than 100, THEN THE Policy_API SHALL apply a page size of 100 and SHALL report the applied value in the response `pageSize`.
9. THE Policy_API SHALL set `totalCount` to the number of Policies matching the filters across all pages, and `totalPages` to `ceil(totalCount ÷ pageSize)` using the applied page size (0 when `totalCount` is 0).
10. WHEN `page` is greater than `totalPages`, THE Policy_API SHALL return HTTP 200 with an empty `items` array and the correct `totalCount` and `totalPages`.
11. IF `page` or `pageSize` is not an integer of at least 1, `status` is not exactly one of `Active`, `Cancelled`, or `Expired`, or the trimmed `query` is longer than 100 characters, THEN THE Policy_API SHALL reject the request with `VALIDATION_FAILED` and an `errors` entry for each failing parameter, keyed by parameter name (`NFR2-3`). Error codes are taken only from `NFR2-2`.
12. THE Policy_API SHALL change no stored data when serving `EP-08`, so that two requests with no intervening write and the same today return identical bodies.

### Requirement 2: EP-08 Search Policies (R06-API)

**User Story:** As a developer, I want the `EP-08` parameters and response fixed, so that the search page and the Policy_API integrate without ambiguity.

#### Acceptance Criteria

1. THE Policy_API SHALL serve `GET /api/policies` (`EP-08`) with optional query parameters `query`, `status`, `page`, and `pageSize`, accepting the headers of `CONTRACT-2`, and SHALL respond with HTTP 200 (`CONTRACT-7`).
2. THE Policy_API SHALL return a body `{ items, page, pageSize, totalCount, totalPages }`, where each item has `policyNumber`, `businessName`, `businessType`, `insuredValue`, `annualPremium`, `status`, `termStart`, and `termEnd`, formatted per `CONTRACT-1`, with `insuredValue` and `annualPremium` taken from the latest Policy_Version.
3. IF the request is rejected, THEN THE Policy_API SHALL respond with Problem_Details per `NFR2-1`.

Request: `GET /api/policies?query=taller&status=Active&page=1&pageSize=20`

```json
{
  "items": [
    { "policyNumber": "NGC-2026-000057", "businessName": "Taller Ruiz SL", "businessType": "Workshop",
      "insuredValue": 400000.00, "annualPremium": 1800.00, "status": "Active",
      "termStart": "2026-06-01", "termEnd": "2027-05-31" },
    { "policyNumber": "NGC-2026-000042", "businessName": "Taller Gómez", "businessType": "Workshop",
      "insuredValue": 200000.00, "annualPremium": 900.00, "status": "Active",
      "termStart": "2026-04-07", "termEnd": "2027-04-06" }
  ],
  "page": 1, "pageSize": 20, "totalCount": 2, "totalPages": 1
}
```

Rejection `400` for `?page=0&pageSize=abc`:

```json
{
  "type": "https://northgate.example/errors/validation-failed", "title": "Validation failed", "status": 400,
  "detail": "One or more parameters are invalid.", "errorCode": "VALIDATION_FAILED",
  "traceId": "5b9e2d71-0c4a-4f8e-a3d6-7e1f0b2c9a58",
  "errors": {
    "page": [{ "errorCode": "VALIDATION_FAILED", "message": "page must be an integer of at least 1." }],
    "pageSize": [{ "errorCode": "VALIDATION_FAILED", "message": "pageSize must be an integer of at least 1." }]
  }
}
```

### Requirement 3: Search Page (R06-UI)

**User Story:** As an agent, I want a search page with a text box, a status filter, and paging, so that I can browse and open policies.

#### Acceptance Criteria

1. THE Agent_App SHALL display a search box (maximum 100 characters), a status dropdown with `All`, `Active`, `Cancelled`, and `Expired` (`All` sends no `status`), and a pager, and SHALL load results from `EP-08` (`CONTRACT-5`).
2. THE Agent_App SHALL display each result row with policy number, business name, business type, insured value, annual premium, status, and term, and SHALL show the current page, `totalPages`, and `totalCount`.
3. WHEN the agent changes the query or the status, THE Agent_App SHALL request page 1.
4. WHEN the agent clicks a result row, THE Agent_App SHALL open that Policy's page (`sbp-r05-history`, `EP-07`).
5. WHEN `items` is empty, THE Agent_App SHALL display "No policies match your search." instead of the results table.
6. IF `EP-08` returns an error, THEN THE Agent_App SHALL display it per `NFR2-5`, `NFR2-6`, and `NFR2-7`, keeping the entered query and selected status.

## Test cases

Fixed clock (`Europe/London`), today 2026-09-01. Seed: A `NGC-2026-000001` "Taller Ruiz SL" Active; B `NGC-2026-000002` "Café Sol" cancelled effective 2026-08-15; C `NGC-2025-000003` "Ruiz Office" term ended 2026-08-31; D `NGC-2026-000004` "Bar Ruiz" cancellation scheduled for 2026-10-01; 25 further Active policies whose names and numbers do not contain "ruiz".

| ID | Criteria | Setup / Action | Expected |
|---|---|---|---|
| TC-R06-01 | R06-SEARCH-1 | `query=  RUIZ ` | A, C, D (trimmed, case-insensitive, name match) |
| TC-R06-02 | R06-SEARCH-1 | `query=2026-000002` | B only (policy number match) |
| TC-R06-03 | R06-SEARCH-2, 7, 9 | No parameters | 20 items, `page` 1, `pageSize` 20, `totalCount` 29, `totalPages` 2 |
| TC-R06-04 | R06-SEARCH-3, 5 | `query=ruiz&status=Active` | A and D (scheduled cancellation is `Active`) |
| TC-R06-05 | R06-SEARCH-3, 4 | `status=Expired`, then clock moved to 2026-10-01 and `status=Cancelled` | C first; then B and D, with no write in between |
| TC-R06-06 | R06-SEARCH-6 | Two policies with equal issue timestamp | Newer issue first; ties by policy number ascending |
| TC-R06-07 | R06-SEARCH-8 | `pageSize=500` | `pageSize` 100 in response; at most 100 items |
| TC-R06-08 | R06-SEARCH-10 | `page=9` | 200, `items` empty, `totalCount` 29, `totalPages` 2 |
| TC-R06-09 | R06-SEARCH-11 | `page=0&pageSize=abc` | 400 `VALIDATION_FAILED`, `errors` keys `page` and `pageSize` |
| TC-R06-10 | R06-SEARCH-11 | `status=Open`; `query` of 101 characters | 400 `VALIDATION_FAILED` with `errors.status`; 400 with `errors.query` |
