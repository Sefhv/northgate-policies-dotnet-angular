# Technical Assessment — Submission

This repository is your submission. Fill in this README, the questionnaire answers, and the technical exercise, then send us the repository URL.

## Before you start

- **The repository will be public.** Do not include any confidential information, in particular nothing that belongs to your current or previous employers.
- **Do not include your CV** or personal data (phone, address, national ID). Your CV is sent to us separately.
- **AI use.** The questionnaire is solved individually and without AI tools. The technical exercise requires AI tools, working from a specification. Declare what you used in the sections below.
- You are responsible for everything you deliver. In the interview you will be asked to explain it.

## What to deliver and where

| Part | Where | Indicative time |
|------|-------|-----------------|
| Questionnaire (16 scenarios) | Answers go in `cuestionario/respuestas.md`; the scenarios are in `cuestionario/PREGUNTAS.md` | 2-3 hours |
| Technical exercise | Statement in `prueba/ENUNCIADO.md`; your specification in `prueba/especificacion/`, backend code in `prueba/src/backend/`, frontend code in `prueba/src/frontend/`, tests in `prueba/tests/` | about 4 hours |
| This README | Complete every section below | included above |
| **Total** | | **about 6-7 hours** |

Use your own pace: commit as you work. Your commit history is part of what we read.

---

## AI tools used

| Tool | Used for |
|---|---|
| **Kiro** (AWS agentic IDE, model selection "Auto", including sub-agents) | Drafting specification documents (requirements, design, task list), generating backend (.NET 9) and frontend (Angular) code, generating unit/integration tests, translating the specification, and assisting with output verification |

How it was used:

- **Specification first.** Requirements were drafted with Kiro from `prueba/ENUNCIADO.md` and reviewed by me point by point. The review log is recorded in [`prueba/especificacion/00-review-decisions.md`](prueba/especificacion/00-review-decisions.md) (seven review comments, each with my observation, check against the brief, and final decision). The specification was committed before writing implementation code.
- **Code from the spec.** Each implementation task was generated against an explicit specification requirement ID, and every test references the acceptance criterion it verifies (see [`prueba/tests/TRACEABILITY.md`](prueba/tests/TRACEABILITY.md)).
- **Parallel sub-agents.** Once the foundation layer was established, one sub-agent implemented the policy endpoints (R02–R06) while another built the Angular application in parallel against the written API contract. I integrated, smoke-tested, and verified both components end-to-end.
- **Questionnaire answered without AI tools.** `cuestionario/respuestas.md` was completed manually and independently without AI assistance.

## Specification summary

Full specification: [`prueba/especificacion/`](prueba/especificacion/). Start with [`00-scope-and-plan.md`](prueba/especificacion/00-scope-and-plan.md).

**Structure.** One foundation spec holds every shared rule; one spec per user story cites those rules by stable id instead of copying them, so a rule exists in one place only.

| Spec | Content |
|---|---|
| `sbp-00-foundation` | Glossary, assumptions, rating (`RATE`), pro-rata (`PRORATA`), derived statuses (`STATUS`), traceability (`NFR1`), error format (`NFR2`), API conventions and endpoint catalogue (`CONTRACT`); plus design and task list |
| `sbp-r01-quote` … `sbp-r07-quote-review` | One per brief requirement: EARS acceptance criteria, exact JSON payloads, UI criteria and a table of test cases with computed amounts |

**Scope.** All of R01–R07, NFR1 and NFR2 are specified and implemented. Out of scope: authentication, provisional cover, trial policies, renewals, reinstatement, revoking a scheduled cancellation, payments.

**Main requirements, in one line each.**
- R01: quote with premium per the rating rules, start date today…+60, valid 30 days.
- R02: issue from an approved, unexpired quote whose start date has not passed; one policy per quote, even under concurrent requests.
- R03: endorse the insured value; adjustment = (new − current annual premium) × days remaining ÷ days in term.
- R04: cancel today (immediate) or on a later date in the term (scheduled); refund = current annual premium × days remaining ÷ days in term.
- R05: history of versions and signed movements, premium in force = sum of movements.
- R06: search by number or name, filter by status, paginated.
- R07: review required above 1,000,000, or above 250,000 for Restaurant and Workshop; configurable, visible to the agent.
- NFR1: every movement records agent id, UTC time, reason and correlation id; movements and versions cannot be changed.
- NFR2: one Problem Details format with a closed list of 20 error codes, each with one HTTP status.

**Key assumptions.**
- "Today" is the calendar date in `Europe/London`; audit timestamps are UTC.
- Money is rounded once, half away from zero, to 2 decimals; days are never rounded.
- Pro-rata uses actual days (365, or 366 when the term contains 29 February), so cancelling on the start date refunds exactly 100 %.
- A term ends the day before the same date one year later (2026-04-07 → 2027-04-06).
- A quote can be issued only while today ≤ its start date and ≤ its expiry date (no retroactive cover).
- `Cancelled` and `Expired` are derived from dates, never stored; a scheduled cancellation leaves the policy `Active` until its date.
- Single agent role: the agent id arrives in `X-Agent-Id` and is trusted; the approver may be the creator.

## Decisions taken

| Decision | Why |
|---|---|
| Foundation spec + one spec per user story | Rating, pro-rata, errors and audit are shared by several stories; one source per rule avoids contradictions, and each story stays small enough to implement and review alone |
| SQLite + EF Core 9 | Nothing to install for the reviewer, yet real SQL: transactions, unique indexes (one policy per quote) and triggers (immutable movements) |
| Money stored as integer cents | SQLite has no decimal type; cents are exact and can be summed in SQL |
| Rating, pro-rata and statuses as pure functions | The rules that carry money are tested without database or HTTP; the spec's worked examples are unit tests |
| Statuses derived from dates | No background job; the status always matches "today"; a scheduled cancellation becomes `Cancelled` on its date without any write |
| Refund recorded when the cancellation is requested | Who, when and why are captured at request time; nothing has to run later |
| Two layers of immutability (EF interceptor + SQLite triggers) | Movements cannot be changed through the application or through direct SQL |
| One error pipeline (`DomainException` → Problem Details) with a closed code catalogue | Every rejection has the same shape, a stable `errorCode`, and the request's correlation id as `traceId` |
| Correlation id per request (`X-Correlation-Id`) | Links the movement, version, error shown to the agent and log lines of one operation |
| Review rule read from configuration at startup, snapshot stored on each quote | Changing it needs no code; invalid values stop the API; a later change does not rewrite existing quotes |
| Angular dev proxy instead of CORS | The app uses relative URLs; no CORS configuration |
| Fixed clock in tests | Every date rule is tested with the exact dates of the spec examples |

More detail: decision record in [`sbp-00-foundation/design.md`](prueba/especificacion/sbp-00-foundation/design.md).

## Options discarded

| Option | Reason |
|---|---|
| Quote as a provisional policy giving limited services (proposed in my own review) | The brief says a quote is not a contract until issued; it would be provisional cover, which is a different product |
| Trial policies | A policy is a 12-month contract with a premium; the "try before committing" need is already met by the quote |
| Mandatory 7–30 day notice before a cancellation | The brief allows an effective date of today, so a mandatory notice would contradict it; future cancellation is supported instead |
| Revoking a scheduled cancellation | Needs a compensating movement type the brief does not define |
| Monthly or 30/360 pro-rata, or a fixed 365-day denominator | The brief requires proportion to days remaining; a fixed 365 would refund more than the premium in leap terms |
| Storing `Cancelled` / `Expired` with a scheduled job | Extra moving part; derived status is always correct |
| One independent spec per story with no shared base | Would duplicate rating, pro-rata and errors in several places |
| EF Core InMemory provider | No constraints, no transactions: tests could pass on behaviour that fails in a real database |
| SQL Server or PostgreSQL | Better for production, but the reviewer would need to install or run a server |
| CQRS / mediator / repository layer over EF | More code without more tested rules in a 4-hour budget |
| EF migrations | One schema version and no data to keep; `EnsureCreated` is enough (noted as a simplification) |
| Minimal APIs | Controllers give one place to map every binding and JSON error to the common error format |

## Corrections made to AI output

| What the AI produced | Problem | How it was detected | What I did |
|---|---|---|---|
| First requirements draft allowed issuing a quote after its start date | Retroactive cover: a loss already suffered could be insured | My review of the draft | Issue only while today ≤ start date (`QUOTE_START_DATE_PASSED`); decision 1 |
| Draft marked a policy `Cancelled` immediately, even with a future effective date | The policy still had cover until that date | My review (scheduled cancellation) | Statuses derived from dates; scheduled cancellation stays `Active`; decision 4 |
| Draft refunded on a fixed basis unclear for leap years | Could refund more than the premium | My review | Actual/actual basis with worked examples as tests; decision 3 |
| R05 history example computed the refund on the premium before the endorsement | Contradicted the pro-rata rule (base = latest version) | Cross-checking the example's arithmetic against `PRORATA-1` | Example and tests recomputed with consistent amounts |
| R03/R04 rejection order put "policy not found" before the agent-id check | Impossible with a global filter that runs first | Writing the design | Agent check first in every order; specs aligned |
| Design comment said a term starting 29 February keeps 366 days | Wrong: it gives a 365-day term | Running the formula in .NET | Comment fixed; edge case listed as an open point |
| Error message formatted amounts with the server culture (`10.000,00` on a Spanish machine) | Same API answered differently per server | Manual smoke test against the running API | Invariant culture; test runs under `es-ES` |
| Every expected business rejection was logged as an error with a stack trace | Real failures would be buried | Reading the API log during the smoke test | Framework log category filtered; real 500s still logged with correlation id |
| Used `ExceptionHandlerOptions.SuppressDiagnosticsCallback` | Exists only from .NET 10; build failed | Compiler error | Replaced by a log filter available in .NET 9 |
| Tests used `FakeTimeProvider` with a shared host | It refuses to move the clock back; dozens of tests failed | Test run | Small settable `TimeProvider` for tests; design updated |
| Test fixture with two public constructors | xUnit rejects it; all tests failed at once | Test run, detailed failure message | Second constructor replaced by a factory method |
| Policy number design used `UPDATE … RETURNING` | Implementation used a concurrency token instead | Comparing code with design | Design updated to what is implemented, and tested under concurrent issue |
| Spanish translation of the spec mixed terms (suplemento/endoso, anulación/cancelación, presupuesto/cotización) | Inconsistent vocabulary | Reading the translated files | Fixed glossary and a search that confirms no mixed terms remain |

## How to run the tests

Prerequisites: **.NET SDK 9** and **Node.js 24** (npm). No database server: SQLite is a file created on first start.

**Backend tests** (xUnit; unit + API integration tests on an in-memory SQLite database with a fixed clock, 177 tests):

```bash
dotnet test prueba/Northgate.Policies.sln
```

**Frontend tests** (Vitest, 22 tests, next to the code as `*.spec.ts`):

```bash
cd prueba/src/frontend
npm install
npm test -- --watch=false
```

**Where tests live.** Backend tests are in `prueba/tests/Northgate.Policies.Tests/` as the brief asks. Frontend tests are next to the components they test, which is the Angular convention. Criterion → test map: [`prueba/tests/TRACEABILITY.md`](prueba/tests/TRACEABILITY.md).

**Run backend and frontend together, from a clean checkout.**

1. Terminal 1, API on `http://localhost:5080` (creates `policies.db` on first start):
   ```bash
   cd prueba/src/backend/Northgate.Policies.Api
   dotnet run
   ```
2. Terminal 2, Angular app on `http://localhost:4200` (its dev server forwards `/api` to the API):
   ```bash
   cd prueba/src/frontend
   npm install
   npm start
   ```
3. Open `http://localhost:4200`. Try: new quote Workshop 1,200,000 (needs review) → Approve → Issue → endorse → cancel with a date one week ahead → search "ruiz".

**Integration smoke test** against the running API, directly or through the Angular proxy (Windows PowerShell):

```powershell
powershell -ExecutionPolicy Bypass -File prueba/smoke-test.ps1
powershell -ExecutionPolicy Bypass -File prueba/smoke-test.ps1 -Base http://localhost:4200/api
```

It runs quote → approve → issue → endorse → scheduled cancellation → history → search, plus the main rejections, and prints every response.

To reset the data, stop the API and delete `prueba/src/backend/Northgate.Policies.Api/policies.db`.

## Observations

**Known limits.**
- No authentication: `X-Agent-Id` is trusted (allowed by the brief). The approver of a quote may be the same agent who created it.
- Two endorsements or cancellations of the same policy at the same instant are not handled (no spec requires it); the second can return a 500. Fix: optimistic concurrency token on the policy, mapped to 409.
- Search ignores case only for ASCII letters (SQLite `lower()`), so `CAFÉ` does not find `Café`.
- SQLite allows one writer at a time; fine for this exercise, a server database for production.
- Schema created with `EnsureCreated`, not migrations.
- The UI was checked by unit tests, a build, and by hand; there are no automated browser tests.
- Error messages and UI text are in English only.

**With more time.**
- Playwright end-to-end tests for the main flows.
- Concurrency token on `Policy` and a test for simultaneous endorsements.
- EF migrations and a server database (SQL Server or PostgreSQL) behind the same code.
- Real authentication with roles, so that the approver of a quote must differ from its creator.
- Revocation of a scheduled cancellation through a compensating movement.
- Refresh the review-rule configuration without a restart.

**Other notes for the reader.**
- `.kiro/specs/` is the working copy of the specification used by the IDE; `prueba/especificacion/` is the delivered copy (same content). `.kiro/specs/small-business-policies/` is the first single-document draft, kept for history.
- The commit history follows the plan: package import → specification → foundation design → foundation code → R01/R07 → R02–R06 → Angular app → README.
