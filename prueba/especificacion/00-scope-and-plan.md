# Scope and plan

> Decides what is built in the ~4 hours and what stays specified only.
> Not a feature spec: it has no design or tasks. Rules live in the specs listed below.

## Spec index

| Spec | Covers | Priority | Status | Endpoints |
|---|---|---|---|---|
| [`sbp-00-foundation`](sbp-00-foundation/requirements.md) | Glossary, assumptions, rating, pro-rata, statuses, NFR1, NFR2, contract | P1 (first) | Implemented ([design](sbp-00-foundation/design.md), [tasks](sbp-00-foundation/tasks.md)) | catalogue EP-01..10 |
| [`sbp-r01-quote`](sbp-r01-quote/requirements.md) | R01 — Quote | P1 | Implemented | EP-01, EP-02, EP-09 |
| [`sbp-r02-issue`](sbp-r02-issue/requirements.md) | R02 — Issue | P1 | Implemented | EP-04 |
| [`sbp-r03-endorsement`](sbp-r03-endorsement/requirements.md) | R03 — Endorsement | P1 | Implemented | EP-05 |
| [`sbp-r04-cancellation`](sbp-r04-cancellation/requirements.md) | R04 — Cancellation | P1 | Implemented | EP-06 |
| [`sbp-r05-history`](sbp-r05-history/requirements.md) | R05 — History | P1 | Implemented | EP-07 |
| [`sbp-r06-search`](sbp-r06-search/requirements.md) | R06 — Search | P2 | Implemented | EP-08 |
| [`sbp-r07-quote-review`](sbp-r07-quote-review/requirements.md) | R07 — Review of quotes | P2 (minimal version before the cut line) | Implemented | EP-03, EP-10 |

Status values: **Designed** (requirements + design), **Specified** (requirements only), **Partial** (some criteria implemented; the gaps are listed in the spec header), **Implemented** (all criteria implemented and tested). Update the header of each spec and this table as work progresses.

Reviewed decisions: [`00-review-decisions.md`](00-review-decisions.md).

## Priorities

- **P1 (must):** foundation (NFR1, NFR2, contract conventions), R01, R02, R03, R04, R05.
- **P2 (should):** R07 minimal (rule, approve, reason visible), R06, correlation id (`NFR1-8..10`).
- **Never in this delivery:** everything listed as out of scope in `sbp-00-foundation` (provisional cover, trial policies, mandatory notice, revocation of a scheduled cancellation, renewals, reinstatement, authentication).

## Dependency order

foundation → R01 → R07 (sets R01's initial status and R02's precondition) → R02 → R03 and R04 → R05 → R06.

Without R07, every quote is created `Approved` and the rule is a single toggle point in quote creation, so cutting R07 does not break R01 or R02.

## 4-hour plan (indicative)

| Block | Min | Content |
|---|---|---|
| 0:00–0:25 | 25 | Specs finished and exported. First commit: specification only |
| 0:25–0:45 | 20 | Backend base: errors (NFR2), `X-Agent-Id`, Europe/London clock, immutability (NFR1) |
| 0:45–1:15 | 30 | R01 quote + rating tests |
| 1:15–1:40 | 25 | Angular: quote form and error interceptor |
| 1:40–2:00 | 20 | R02 issue. Checkpoint: if late, R07 and R06 stay specified only |
| 2:00–2:40 | 40 | R03 endorsement and R04 cancellation with shared pro-rata + tests |
| 2:40–3:10 | 30 | R05 history and policy page |
| **Cut line** | | |
| 3:10–3:30 | 20 | R07 minimal (rule, approve, reason visible) or buffer |
| 3:30–4:00 | 30 | README, spec statuses, criterion → test matrix |

## Definition of done for a spec

1. Every acceptance criterion is implemented or explicitly listed as a gap in the spec header.
2. Every row of the spec's "Test cases" table has an automated test, or is listed as a gap.
3. The spec status here and in its header is updated.
4. The README records what was cut and why.

## Rules for the specification copies

- `.kiro/specs/` is the working copy; `prueba/especificacion/` is the delivered copy. Copy always in that direction, never edit the delivered copy.
- `.kiro/specs/small-business-policies/` is the first single-document draft, kept for history. It is superseded by the specs above and is not delivered.
