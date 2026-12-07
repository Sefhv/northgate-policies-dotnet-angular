# Requirements review: decisions

> Record of the review of the first requirements draft (before implementation).
> Each item records the business owner's comment, the check against `prueba/ENUNCIADO.md`, and the decision taken.
> The brief is the source of truth: where a comment contradicts it, the conflict is recorded and the item is left out of scope.

| # | Topic | Verdict | Decision |
|---|-------|---------|----------|
| 1 | Issue limit / provisional policy | Limit: compatible with adjustments. Provisional policy: contradicts the brief | Issue only while today ≤ start date and ≤ expiry date. No provisional cover |
| 2 | Review of high-value quotes / trial policy | Rule: compatible. Trial policy: contradicts the brief | Keep the two-condition, configurable rule. No trial policies |
| 3 | Pro-rata and leap years | Compatible with adjustments | Actual days (actual/actual). Round the amount, not the days |
| 4 | Scheduled cancellation | Scheduled: compatible. Mandatory notice: contradicts. Revocation: out of scope | Immediate or future cancellation; the policy stays active until the effective date |
| 5 | Traceability id | Compatible with adjustments | Add `X-Correlation-Id` alongside `X-Agent-Id` |
| 6 | Error mapping | Compatible | No change; add the new codes from this review |
| 7 | Priorities and spec structure | Compatible with adjustments | Foundation spec + one spec per user story + scope-and-plan document |

---

## 1. Limit for issuing from a quote

**Comment:** issuing after quoting is valid, but there must be a limit. In the business owner's company, a quote works as a provisional policy that only allows medical guidance calls, with no charge.

**Check:**
- A limit is needed. The draft allowed issuing after the start date had passed, which creates retroactive cover: a loss that has already happened could be insured. R01, R03 and R04 all forbid past dates, so issuing follows the same line.
- A provisional policy does not fit. Northgate insures small-business premises and contents; medical guidance belongs to another line (health/assistance). The brief also says a quote "is not a contract until a policy is issued": granting a service from a quote turns it into provisional cover.

**Decision:**
- A quote can be issued only while today is on or before its start date **and** its expiry date (creation + 30 days). After the start date it is rejected with `QUOTE_START_DATE_PASSED` (409) and the agent re-quotes; the premium is the same because rating is deterministic.
- The UI shows an "issue by" date equal to the earlier of the expiry date and the start date.
- Out of scope: provisional cover (cover notes / binders) or any service granted from a quote.

## 2. Quote review rule (R07)

**Comment:** the higher-value quotes should be reviewed, because a high-risk policy is more dangerous. It also suggests using the policy as a "trial" so the customer can decide.

**Check:**
- The draft rule is already based on insured value: above 1,000,000 in general, or above 250,000 for Restaurant and Workshop.
- Keeping the business type is supported by the brief's data: insured value measures the maximum loss and the rate indicates claim likelihood. Workshop pays 3.75 times the Office rate (4.50 vs 1.20).
- A trial policy does not fit: a policy is a 12-month contract with a premium (R02, R04). The "try before committing" need is already met by the quote, an offer with no contract.

**Decision:**
- Keep the two-condition rule, with the three parameters in configuration (`ReviewRule` in `appsettings.json` or environment variables).
- If the high-risk type set is left empty, only the general threshold applies, so the rule can become value-only with no code change.
- Out of scope: trial or provisional policies.

## 3. Pro-rata and rounding

**Comment:** pro-rata should be rounded because years do not always have the same number of days. Policies run, for example, from 7 April 2026 to 6 April 2027.

**Check:**
- The example matches the brief's term definition; the draft already did this.
- The brief requires proportionality to the remaining **days**, so monthly and 30/360 bases are ruled out.
- The leap-year concern is real: a term containing 29 February has 366 days. With actual days in both numerator and denominator (actual/actual), cancelling on the first day returns exactly 100%. A fixed denominator of 365 would refund more than the premium.

| Case (annual premium €1,200.00) | Days remaining | Refund actual/actual |
|---|---|---|
| Term 2026-04-07 → 2027-04-06 (365 days), cancellation 2026-10-07 | 182 | 1,200 × 182/365 = **598.36** |
| Term 2027-04-07 → 2028-04-06 (366 days), cancellation 2027-10-07 | 183 | 1,200 × 183/366 = **600.00** |
| Cancellation on the start date of a leap term | 366 | **1,200.00** |

**Decision:**
- Actual/actual basis: days remaining ÷ actual days in the term (365, or 366 if it contains 29 February).
- The **amount** is rounded once, to 2 decimals, half-up. Days are not rounded.
- A cancellation on the start date refunds exactly the premium in force (premium in force becomes 0.00).
- A refund can never exceed the premium in force.
- An effective date earlier than that of the policy's latest version is rejected, so nothing is recalculated over a premium that was not yet in force (`EFFECTIVE_DATE_BEFORE_LATEST_VERSION`, 422).
- The three examples in the table become test cases.

## 4. Immediate or scheduled cancellation

**Comment:** cancellation can be immediate or future. If future, it is scheduled to give the customer a period (7 days up to a month) to reconsider.

**Check:**
- Future cancellation fits: the brief allows an effective date "today or later and within the term". It also fixes a flaw in the draft, which marked the policy `Cancelled` at once even though cover continued until the effective date.
- A **mandatory** 7–30 day notice contradicts the brief, because it would forbid immediate cancellation.
- Revoking a scheduled cancellation would need a compensating movement type the brief does not define (only issue, endorsement and cancellation exist). It is close to reinstatement, which is already out of scope.

**Decision:**
- The agent picks the effective date: today (immediate) or a future date within the term (scheduled). There is no minimum notice; the UI may suggest a date but does not impose it.
- The refund movement is recorded at request time, with its effective date. Who, when and why are therefore captured with no background process.
- Status is derived: `Cancelled` when the cancellation effective date is today or earlier; before that, the policy stays `Active` with "cancellation scheduled for {date}".
- While a cancellation is scheduled, endorsements and further cancellations are rejected (`CANCELLATION_SCHEDULED`, 409), because they would force recalculating an immutable refund.
- Out of scope and noted in the README: mandatory minimum notice and revocation of a scheduled cancellation (if added later, through a compensating `CancellationReversal` movement).

## 5. Traceability id

**Comment:** a traceability id makes it easier to know which user requested each movement.

**Check:**
- The "who" is already given by `X-Agent-Id`. A correlation id identifies the **request**: it links the movement, the version, the returned error and the logs of one operation. It strengthens NFR1 at little cost.
- ASP.NET Core already adds `traceId` to ProblemDetails; it is made equal to the correlation id so there are not two ids.

**Decision:**
- The API accepts `X-Correlation-Id` (1 to 64 characters `[A-Za-z0-9._-]`), or generates a UUID if missing or invalid, and returns it in the response.
- It is stored with every movement, version and approval, and shown in the history.
- Errors include `traceId` equal to the correlation id, and the UI shows it so the agent can quote it to support.
- It is not used to deduplicate requests.
- Priority 2 within NFR1.

## 6. Error mapping

No change. The closed list gains the new codes from this review:

| Code | HTTP |
|---|---|
| `QUOTE_START_DATE_PASSED` | 409 |
| `CANCELLATION_SCHEDULED` | 409 |
| `EFFECTIVE_DATE_BEFORE_LATEST_VERSION` | 422 |

## 7. Priorities and spec structure

**Comment:** build the core of the policy logic, one spec per user story (R01-spec, R02-spec, …) incrementally, plus another spec to decide what gets worked on, and leave everything not implemented fully specified so continuing later is faster.

**Check:**
- Agreed on the incremental approach and on leaving everything specified. The brief in fact requires R01–R07 to be specified before implementation.
- It should not be presented as a "CRUD": NFR1 forbids changing or deleting movements. It is a lifecycle with business commands (quote, issue, endorse, cancel), with no generic update or delete.
- One spec per user story with no shared base would duplicate rating (R01 and R03), pro-rata (R03 and R04), errors and audit across several specs, and they would end up contradicting each other.
- The "spec to decide activities" is not a feature: it has no design or tasks. It fits better as a scope-and-plan document.

**Decision: hybrid structure.**
- `sbp-00-foundation`: glossary, assumptions, rating, pro-rata, statuses, errors, traceability and contract conventions. Shared rules live only here and the user-story specs cite them by ID.
- One spec per user story (`sbp-r01-quote` … `sbp-r07-quote-review`), each with its status: Implemented, Partial or Specified-only.
- User stories that are only specified carry just `requirements.md`.
- `00-scope-and-plan.md` with scope, priorities, cut line and dependencies.
- The deliverable in `prueba/especificacion/` is a copy of `.kiro/specs/`, always in that direction.

The 4-hour plan and the dependency order are in [`00-scope-and-plan.md`](00-scope-and-plan.md).
