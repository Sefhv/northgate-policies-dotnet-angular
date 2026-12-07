# Criterion → test traceability

Every backend test carries `[Trait("Criterion", "<id>")]` and its name starts with that id, so the link from a requirement to its test can be checked with a text search. Ids are those of the specs in `prueba/especificacion/` (foundation rules such as `RATE-2`, user-story criteria such as `R01-QUOTE-5`, and test-case rows such as `TC-R02-08` or `R04-T4`).

List all tests of one criterion: `dotnet test prueba/Northgate.Policies.sln --filter "Criterion=PRORATA-6"`.

## Foundation (`sbp-00-foundation`)

| Requirement | Criteria covered | Test file |
|---|---|---|
| RATE — rating | RATE-2, -3, -4, -6, -8; properties 1–3 (floor, monotonic, loading boundary) | `Domain/RatingTests.cs` |
| PRORATA — pro-rata | Term end; PRORATA-3, -6 (all worked examples a–d, scheduled, term end, negative), -8..10; properties 4–5 (full refund at start, refund ≤ premium) | `Domain/ProRataTests.cs` |
| STATUS — derived statuses | STATUS-1..5; property 7 (search predicate = status function, every day of a range) | `Domain/StatusAndErrorTests.cs` |
| NFR1 — traceability | NFR1-3 (immutability: EF interceptor and SQLite triggers), -8, -9 (correlation id), -11 (agent id first) | `Api/FoundationApiTests.cs` |
| NFR2 — errors | NFR2-1, -2 (closed catalogue, status per code), -3 (one vs several fields), -4 (500 without leaks) | `Api/FoundationApiTests.cs`, `Domain/StatusAndErrorTests.cs` |
| CONTRACT | CONTRACT-4 (bad JSON, wrong type → VALIDATION_FAILED keyed by field) | `Api/FoundationApiTests.cs` |

## User stories

| Spec | Test cases covered | Extra criteria | Test file |
|---|---|---|---|
| `sbp-r01-quote` | T1–T19 | R01-QUOTE-1..7, -11; R01-API-2, -4..6 | `Api/QuotesApiTests.cs`, `Api/FoundationApiTests.cs` (EP-09) |
| `sbp-r02-issue` | TC-R02-01..09 (incl. two concurrent issues → one policy) | R02-ISSUE-5, -8, -9 | `Api/PoliciesIssueApiTests.cs` |
| `sbp-r03-endorsement` | T1–T14 | R03-ENDORSE-8 (rejection order) | `Api/EndorsementApiTests.cs` |
| `sbp-r04-cancellation` | T1–T14 | R04-CANCEL-5 | `Api/CancellationApiTests.cs` |
| `sbp-r05-history` | TC-R05-01..08 (TC-R05-08 compares the whole body to the spec example) | — | `Api/HistoryApiTests.cs` |
| `sbp-r06-search` | TC-R06-01..10 | — | `Api/SearchApiTests.cs` |
| `sbp-r07-quote-review` | TC-R07-01..13 | R07-RULE-1..7, R07-APPROVE-1, -2, -4, -5, R07-API-3 | `Api/QuoteReviewApiTests.cs` |

## Frontend

UI criteria (`R0x-UI-*`, `NFR2-5..7`) are covered by Vitest unit tests next to the code in `prueba/src/frontend/src/app/` (`*.spec.ts`): both interceptors (headers, Problem Details / network / timeout mapping), `applyFieldErrors`, the error-message map (one entry per Error_Code) and the quote form (field error shown under the input, values kept). Screen flows were checked by hand, not by automated end-to-end tests.

## Not covered by automated tests

- End-to-end browser flows (no Playwright in the time budget).
- Two concurrent endorsements or cancellations of the same policy (not required by the specs; see Observations in the root README).
