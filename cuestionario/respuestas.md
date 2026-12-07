# Answers

Write each answer under the block with the same id. Decision first, then reasoning. Do not copy the scenario back; use its figures and constraints.

---

## Q01

**Decision:** Add a covering composite index on `(customer_id, created_at DESC) INCLUDE (status)` after confirming in the actual execution plan that this is the bottleneck. Build it with `ONLINE = ON` after testing on a restored copy.

**First checks (about an hour):** Capture the actual plan and Query Store history. Slowness only for accounts with 200,000+ orders fits a seek on `customer_id` plus heavy key lookups and a sort. Since nothing was deployed, check what changed Monday: stale statistics, a parameter-sniffing plan regression, or a bulk load. Updating statistics or forcing the prior plan fixes those in minutes.

**Postpone or discard:** Partitioning, archiving, caching, and hardware: too slow for Thursday and they miss the cause. 70% CPU is a symptom of scans and sorts.

**Thursday safety net:** Keyset pagination and a default date window for large customers, a small change one developer can ship.

**I change the plan if:** the plan already uses a good index (pointing to lock contention or I/O limits) or online index creation on 48M rows causes lock waits, in which case I run it off-peak.

---

## Q02

Subject: Document uploads failing for 35% of users – update and plan

Hello Elena,

As of 15:30 today, about 35% of document uploads have been failing since 14:10. Roughly 900 field employees use this service, and their files feed Friday's 17:00 payroll run. Nothing is lost on the payroll side yet since we have until Friday, but affected staff cannot submit documents right now.

Our main hypothesis is that we hit a storage quota limit, though we are still confirming this in the logs.

**Next step:** I am applying a configuration change to raise the limit, which takes about an hour. I will confirm by 16:30 whether uploads are working and message you either way.

In parallel, I am opening a capacity request with the infrastructure team. It normally takes one business day, serving as our backup if the configuration change does not resolve the issue.

If the diagnosis is wrong, I will tell you at 16:30 with a new ETA. Even in the worst case, we have over a day of margin before Friday.

**Workaround:** Ask employees to retry failed uploads and report repeated failures directly to me.

Sergio

---

## Q03

**Decision:** Build a modular monolith deployed as one API on the managed cloud platform (at least two zone-redundant instances) backed by a single relational database. The 15 partner APIs and SPA endpoints share one codebase, split into modules (partner API, SPA backend, pricing, documents) with enforced boundaries. Partner APIs are versioned and separate from SPA endpoints.

**Why:** Six developers and one QA over five months cannot operate a distributed system. Relational data fits one ACID database. 99.9% (~43 minutes downtime/month) is achievable with redundant instances, health checks, zero-downtime slot deployments, and automated backups.

**Handling weekly change:** Isolate pricing and document generation behind interfaces with dedicated tests. Run document generation in a background worker (same codebase, separate process) so rendering load never hurts API availability.

**Give up:** Independent deployment and per-module scaling, relying instead on fast CI pipelines, feature flags, and quick rollbacks.

**Discard:** Microservices (operational cost too high for this team) and NoSQL (unnecessary for relational data).

**Change the decision if:** the team grows past ~12 engineers into separate squads, document rendering threatens partner SLAs, or one partner requires isolated scaling—then extract that module first.

---

## Q04

**Where it hurts most:** The duplicated discount logic in `OrderService` and `OrderPageComponent`. It changes twice a month and caused the three production defects. Duplicated high-churn rules hurt more than file size.

**Resolution:**
1. **Single source of truth in the API:** Extract discount math into a pure `DiscountCalculator` class with unit tests locking in current behavior.
2. **Remove frontend recalculation:** Expose a preview endpoint (`POST /orders/preview`) and delete discount logic from `OrderPageComponent`, using debounced calls if instant UI feedback is needed.
3. **Split `OrderService`:** Extract email sending and the two HTTP clients behind interfaces, keeping EF Core persistence in the service.
4. **Slim down Angular:** Move HTTP calls into an `OrderApiService` and isolate form validators, leaving the component for display.

**Where I deliberately leave violations:** Keep stable, bug-free sections of the large files intact—refactoring untested low-churn code adds risk without cutting defects. Keep basic form validation duplicated in Angular (instant UX) and ASP.NET Core DTOs (security).

**Change the approach if:** business users need self-service rule editing (requiring a rules engine), preview latency hurts UX, or defects shift elsewhere.

---

## Q05

**Decision:** Do not commit the 34-point story. Slice it vertically and commit only Slice 1 (~15 points), well below the 30-point velocity given the 8-day sprint and open questions.

**First ask the product owner:** What is the minimum required for a supplier to register on day one, and is malware scanning legally mandatory at launch or acceptable as a fast follow-up? Also confirm allowed file types and size limits.

**Slices:**
1. **Core upload (committed now):** Upload one file (PDF, JPG, PNG up to 10 MB), store it securely linked to the supplier, show status, and handle errors with retry.
2. **Malware scanning:** Asynchronous virus scan before accepting files (moved to Slice 1 if mandatory at launch).
3. **Approval workflow and polish:** Reviewer queue, approve/reject, notifications, extra formats, resumable uploads.

**Postpone:** Slices 2 to 3 (unless scanning is mandatory). **Discard for now:** Anything not needed to show a supplier uploading a file and seeing its status.

**Sprint review:** Demo Slice 1 end-to-end and agree dates with the sponsor for the rest.

**Acceptance criteria for Slice 1:**
- Logged-in supplier uploads PDF, JPG, or PNG up to 10 MB and sees status "Pending"; other types or larger files fail with a clear message.
- Network/server errors show a message and allow retry.
- Files are stored encrypted and accessible only to the owning supplier and staff.

**Change the plan if:** security mandates synchronous malware scanning at launch or size/type requirements expand sharply.

---

## Q06

**Hypothesis:** Thread pool starvation and socket exhaustion caused by the new partner API call. Low CPU (<40%), flat memory, rising thread count, and socket errors point to worker threads blocking synchronously on the partner's 3–5s tail latency at 600 req/s—typically from sync-over-async (`.Result`/`.Wait()`), unpooled `new HttpClient()`, or missing timeouts.

**Investigate first (about two hours):** Capture `dotnet-counters` and a `dotnet-dump` during an incident to inspect thread pool queue length and blocked stacks. Audit the release diff for `.Result`, `.Wait()`, manual `HttpClient` instantiation, and missing timeouts, correlating spikes with partner latency.

**Contain now, keeping the regulatory change live:**
- Make the partner call fully `async` and use a typed `HttpClient` via `IHttpClientFactory`.
- Add a 1–1.5s timeout wrapped in a Polly circuit breaker and bulkhead so slow partner responses fail fast instead of exhausting threads.
- Gate the partner call behind a feature flag for graceful degradation while preserving the regulatory change.

**Postpone or discard:** Rewriting the data-mapping layer, adding instances (masks the bug and increases partner load), and a full rollback.

**Change the plan if:** dumps show threads blocked inside the mapping layer or database rather than outbound HTTP calls—in which case I profile and optimize the mapper directly.

---

## Q07

Hi team,

Thanks for raising this. I agree the current state management is painful and the Angular upgrade is overdue, so I want to tackle both. However, I cannot approve doing both in the next sprint with our major client release in three weeks.

Combining a two-version framework jump with a state-library rewrite would touch nearly every screen right before launch, introducing high regression risk and making it hard to isolate whether a bug came from Angular or the new store.

Here is my proposal:
1. **Next sprint:** Focus on stabilizing the client release. In parallel on a separate branch, run `ng update` one major version at a time, merging only if full regression tests pass and pausing before sprint mid-point if unstable.
2. **State library:** Write a one-page proposal comparing options and a migration plan for one pilot screen, while freezing any new legacy state code.
3. **Post-release sprint:** Reserve capacity right after launch to migrate the pilot screen and roll out the new store cleanly.

Let's align in today's standup—tell me which pain points slow you down most right now.

---

## Q08

**Decision:** Adopt a signal-based store enforcing a single source of truth—specifically **NgRx SignalStore**—with focused feature stores for filters, selected order, and notifications. Server push updates the notification store directly, and components read signals without keeping local state copies.

**Why:** Stale data happens because multiple `BehaviorSubject` services hold duplicate state mutated from different places, letting screens drift out of sync. Centralizing shared state with explicit update methods eliminates this bug class. With 40 screens expected and a junior on a two-person team, strict conventions matter most. SignalStore has low boilerplate and a simple structure (state, computed, methods) a junior can follow.

**Give up:** Some upfront structure and a brief learning curve compared to ad-hoc services.

**Discard:**
- Full classic NgRx (actions, reducers, effects): excessive boilerplate for two developers.
- Fixing `BehaviorSubject` bugs case by case: technical debt that will multiply across 40 screens.
- Server-state caches alone: they do not manage UI state such as filters and the selected order.

**Change the decision if:** requirements expand to complex event replay, undo/redo, or offline sync (where full NgRx becomes justified).

---

## Q09

**Strategy:** Incremental migration using the **Strangler Fig pattern**, starting with an infrastructure rehost ("lift and shift") to meet the 12-month deadline and strict downtime budget (<2 hours/quarter), followed by progressive module extraction. With zero automated tests and 400 stored procedures, a big-bang rewrite is too risky.

**Order:**
1. **Weeks 1–8 (Safety net):** Put the database schema in source control, set up CI pipelines, add observability, and write end-to-end characterization tests around the six integrations and two incident-prone modules.
2. **Months 2–5 (Cloud rehost):** Migrate SQL Server to Azure SQL Managed Instance (preserving compatibility with the 400 stored procedures) and move the monolith to cloud VMs/App Service behind a reverse proxy. Use continuous log shipping so cutover takes minutes.
3. **Months 4–10 (Strangle volatile modules):** Extract the monthly-changing module first behind the proxy into a modern .NET service, migrating its stored procedures into tested code with shadow comparisons before switching traffic. Next, extract the second incident-heavy module, leaving stable parts for last.

**Point of no return:** Final DNS and database write cutover to the cloud once reverse replication to on-premise is disabled—rehearsed twice with a tested rollback plan.

**Discard:** A full rewrite and converting all 400 stored procedures upfront; neither fits 8 developers in 12 months safely.

**Change the plan if:** characterization reveals stored procedures incompatible with Managed Instance (requiring SQL Server on a cloud VM) or hard on-premise network dependencies.

---

## Q10

**Decision:** Store events in **SQL Server** in one `CustomerEvent` table with typed columns for common attributes (`CustomerId`, `EventType`, `OccurredAt`) plus an `NVARCHAR(MAX)` JSON column for the 30 type-specific payload schemas, backed by a clustered index on `(CustomerId, OccurredAt DESC)`.

**Why:** 95% of reads fetch the last 50 events of one customer, which resolves via a single index range seek. The nightly report joins events directly with the relational customer table, trivial in SQL Server with no ETL. The team knows SQL Server deeply, minimizing operational risk. At 20M events/month (~240M/year, ~20 GB/month at 1 KB/event), monthly partitioning and page compression handle this workload well below the 2,500 EUR/month budget.

**Give up:** Native schema-less document indexing and effortless horizontal write sharding.

**Discard:** Cosmos DB: it fits customer-keyed reads, but the nightly join needs an export pipeline and careful RU modeling to stay under budget. Also 30 tables per event type, which complicates the timeline query.

**Change the decision if:** volume grows 10x+, write contention emerges, or global low-latency reads become required—then move events to Cosmos DB partitioned by `CustomerId` with an analytical feed to SQL.

---

## Q11

**Which concern leads:** The **legal retention requirement (7 years)** leads because it is mandatory, while latency (<300 ms p95), privacy (minimization), and cost shape the design.

**Design:**
- **Off-path capture:** ASP.NET Core middleware copies eligible request/response streams into a bounded `System.Threading.Channels` queue, returning the response immediately without waiting on storage I/O—protecting the 300 ms p95 SLA.
- **Privacy & minimization:** Before writing, redact or tokenize PII (names, national IDs) via envelope encryption with Key Vault-managed keys, isolating token mappings under strict RBAC and audit logs. Capture full 2 MB payloads only on dispute-eligible endpoints, logging metadata and hashes elsewhere.
- **Low-cost immutable storage:** A background worker compresses payloads (JSON compresses well) and writes batches to immutable object storage (WORM) with lifecycle tiering to Archive after 30 days, avoiding costly database or search indexing.

**Discard:** Synchronous database writes, standard application log pipelines for 2 MB PII payloads (cost and exposure), and plain-text national IDs.

**Change the decision if:** the auditor legally requires synchronous persistence before responding (requiring a fast durable log on the hot path), or legal confirms cryptographic payload hashes suffice for disputes.

---

## Q12

**What to do first:** Meet jointly with the Sales Director, Compliance Lead, and Product Owner within two days, bringing historical order data (amount distribution, where the 3-day delay occurs, and how many of the 15% lost deals exceed 50,000) to align on risk-tiered speed.

**Requirements defined:**
- **Functional:**
  1. *Auto-approval (Fast-Track):* Low-risk orders (e.g., <10,000) with standard margins auto-approve immediately.
  2. *Single approval:* Orders between 10,000 and 50,000 require one approver with mobile/email one-click action.
  3. *Dual mandatory approval:* Orders above 50,000 require sequential approval from two distinct roles (Sales + Compliance/Finance); requesters cannot self-approve.
- **Non-functional:**
  1. Immutable audit trail logging approver identity, timestamp, amount, and rule applied.
  2. Approval SLA tracking with automated reminders at 2 hours and escalation to a backup delegate at 4 business hours.

**Discard:** The "skip approval checkbox", which bypasses segregation of duties and fails audits. Also removing approvals entirely.

**Change my decision if:** data shows most of the 15% lost deals exceed 50,000—in which case we prioritize parallel pre-approval during quote negotiation rather than low-value auto-approvals.

---

## Q13

**To:** David Miller, VP of Operations
**Subject:** Decision needed: Two-week delay to onboard Partner 2 safely

Our last three releases produced four integration defects and roughly 120 hours of support. A second partner doubles our integration surface, so repeat incidents are likely and will now hit two partners.

**Proposal:** Move Partner 2's go-live by two weeks. Two developers will spend ~80 hours building automated contract tests and a CI pipeline gate that blocks releases breaking agreed partner contracts.

**Cost and risk:** Investing 80 hours upfront costs less than the 120 hours already lost to reactive support. Without automated gates, we risk damaging trust with the new partner during their critical first weeks while degrading service for our existing partner.

**What we give up:** Two weeks of initial volume from Partner 2.

**Alternative if the date cannot move:** Launch on the original date with a tightly restricted pilot scope (one endpoint, capped volume) while adding contract tests over the next two weeks, accepting higher incident risk.

**Decision needed:** Please confirm by Wednesday whether you approve the two-week delay (recommended) or the restricted pilot launch.

---

## Q14

**Check first (30–60 minutes):** Profile with Chrome DevTools Performance and Angular DevTools while WebSocket updates run. Check change detection frequency and duration, and layout cost. Prime suspect: 800 rows without `trackBy` plus a relative-time pipe recalculating every cycle, triggered every 2 seconds by the socket.

**Change now (low-risk fixes for Friday):**
1. Add `trackBy` (by `order.id`) to `*ngFor` so Angular stops recreating 800 DOM nodes on each update.
2. Switch list and row components to `ChangeDetectionStrategy.OnPush` and apply socket updates immutably so unchanged rows are skipped.
3. Replace the per-cycle relative-time pipe/method with a pure pipe driven by one shared 60-second timer.

**Postpone:** CDK Virtual Scrolling and server pagination, too risky before Friday.

**Discard:** Detaching `NgZone` globally as a first step—it masks the root cause and risks stale UI bindings.

**Change the plan if:** profiling shows WebSocket bursts firing dozens of times per second (requiring RxJS `bufferTime(500)`) or heavy browser layout cost on 800 rows even with `OnPush` (requiring virtual scroll immediately).

---

## Q15

**Principles in tension:** **DRY** (creating `Utils` to avoid duplication) conflicts with **loose coupling**, **Single Responsibility (SRP)**, and **independent deployability**. One package of 120 unrelated helpers makes four services depend on unused code, so a small edit forces coordinated redeploys.

**Do now (within two weeks, protecting the release in three):**
1. **Enforce semantic versioning:** Publish `Utils` to a private NuGet feed and pin explicit versions in each service so upgrades are opt-in rather than forcing simultaneous redeploys.
2. **Add a CI breaking-change check:** Fail builds if public signatures change without a major version bump.
3. **Audit method usage:** Map which of the 120 methods each service actually calls to spot coupling hotspots.

**Defer:** Splitting `Utils` into cohesive domain packages (e.g., `Company.Dates`, `Company.Validation`) and moving single-use helpers into their owning services, incrementally after the release.

**Where I let a principle bend:** Deliberately bend **DRY** by duplicating small, trivial helpers (5–10 lines of formatting or validation) inside individual services rather than sharing them—minor duplication is cheaper than deployment coupling.

**Change my approach if:** the audit reveals volatile business or security rules (e.g., tax or encryption logic) where duplication creates compliance risk, prioritizing immediate extraction into a versioned domain package.

---

## Q16

Subject: Recommendation on mandatory AI coding assistants

My recommendation: **do not make AI coding assistants mandatory yet.** Keep them optional under clear review rules and re-evaluate next quarter with delivery metrics.

Our six-person team piloted an assistant for six weeks, revealing an important trade-off:
- **More code volume:** Developers submitted 30% more pull requests (code changes).
- **Slower reviews:** Peer review time rose 25% because engineers had to inspect more generated code.
- **Quality incidents:** Two production bugs came from AI-generated code that was not reviewed thoroughly.
- **Unchanged safeguards:** Automated test coverage stayed flat, offering no extra protection against regressions.

While the vendor's "40% faster" figure measures typing speed, software delivery is bottlenecked by review, testing, and reliability—not typing. Mandating the tool now would increase licensing costs and defect risk without proving faster end-to-end delivery.

**Next step:** Keep licenses available for developers who find them useful, enforce strict peer review and test coverage on all generated code, and review cycle-time and defect numbers in 90 days before deciding on a mandate.

Sergio