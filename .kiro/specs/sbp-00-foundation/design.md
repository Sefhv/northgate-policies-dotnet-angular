# Design Document

> Foundation (sbp-00-foundation) — technical design
> Status: Implemented
> Implements: `RATE`, `PRORATA`, `STATUS`, `NFR1`, `NFR2`, `CONTRACT` of `requirements.md`, and the shared structure used by `sbp-r01` … `sbp-r07`.

## Overview

One .NET 9 Web API, one xUnit test project and one Angular 22 application. The backend is a single project organised by feature; business rules are pure static functions with no I/O, so the rules that carry the money (rating, pro-rata, statuses) are tested without a database or HTTP. EF Core with SQLite persists the data. Cross-cutting concerns (errors, correlation id, agent id, clock, immutability) are solved once here and reused by every user-story spec.

Design principles, in priority order:

1. **Correct money and dates first.** Rating, pro-rata and status derivation are pure functions with the worked examples of the requirements as unit tests.
2. **One way to fail.** Every rejection is a `DomainException` with an Error_Code from the closed catalogue, turned into Problem Details in one place.
3. **Fit the 4-hour budget.** No CQRS, mediator, repository layer over EF, or separate domain assembly. Each of those would add code without adding a tested rule.

## Architecture

```mermaid
flowchart LR
  subgraph Browser
    UI[Angular Agent_App<br/>features: quote, policy, search]
    INT[HTTP interceptors<br/>headers · errors · timeout]
  end
  subgraph Policy_API [.NET 9 Policy_API]
    MW[CorrelationIdMiddleware]
    F[AgentIdFilter]
    C[Controllers<br/>Quotes · Policies · Reference · ReviewRule]
    S[Feature services]
    D[Domain rules<br/>Rating · ProRata · PolicyStatusRules]
    EH[ProblemDetailsExceptionHandler]
    DB[(SQLite<br/>policies.db)]
  end
  UI --> INT -->|/api via dev proxy| MW --> F --> C --> S --> D
  S --> DB
  C -. DomainException .-> EH
```

Request pipeline order: `CorrelationIdMiddleware` → exception handler → routing → `AgentIdFilter` (POST only) → model binding → controller → feature service → `SaveChanges` (with the immutability interceptor) → response.

### Repository layout

```
prueba/
├── Northgate.Policies.sln
├── src/
│   ├── backend/Northgate.Policies.Api/
│   │   ├── Program.cs
│   │   ├── appsettings.json              # ConnectionStrings, ReviewRule
│   │   ├── Domain/                       # entities + pure rules (no EF, no HTTP)
│   │   │   ├── Money.cs  Rating.cs  ProRata.cs  PolicyStatusRules.cs
│   │   │   └── Quote.cs  Policy.cs  PolicyVersion.cs  PremiumMovement.cs  BusinessType.cs
│   │   ├── Infrastructure/
│   │   │   ├── AppDbContext.cs  MoneyConverter.cs  ImmutabilityInterceptor.cs
│   │   │   ├── DatabaseInitializer.cs     # EnsureCreated + triggers
│   │   │   ├── PolicyNumberGenerator.cs   # NGC-YYYY-NNNNNN
│   │   │   └── BusinessCalendar.cs        # "today" in Europe/London
│   │   ├── Http/
│   │   │   ├── Errors/   ErrorCode.cs  ErrorCatalog.cs  DomainException.cs  FieldError.cs
│   │   │   │             ProblemDetailsFactoryExtensions.cs  ProblemDetailsExceptionHandler.cs
│   │   │   └── Context/  CorrelationIdMiddleware.cs  AgentIdFilter.cs  RequestContext.cs
│   │   └── Features/
│   │       ├── Quotes/      QuotesController.cs  QuoteService.cs  QuoteDtos.cs  ReviewRuleOptions.cs
│   │       ├── Policies/    PoliciesController.cs  PolicyService.cs  PolicyDtos.cs  PolicySearch.cs
│   │       └── Reference/   ReferenceController.cs
│   └── frontend/                         # Angular workspace "northgate-agent-app"
│       ├── proxy.conf.json               # /api → http://localhost:5080
│       └── src/app/  core/  shared/  features/{quote,policy,search}/
└── tests/Northgate.Policies.Tests/
    ├── Domain/        RatingTests.cs  ProRataTests.cs  PolicyStatusRulesTests.cs
    ├── Api/           ApiFactory.cs  QuotesApiTests.cs  PoliciesApiTests.cs  ErrorFormatTests.cs …
    └── Support/       FakeClock.cs  RequestBuilders.cs
```

Frontend unit tests (`*.spec.ts`) live next to the code they test, which is the Angular convention; the root `README.md` states this, as the brief allows.

## Components and Interfaces

### Backend style: controllers

Controllers with `[ApiController]`, one per endpoint group (`QuotesController`: EP-01, EP-02, EP-03; `PoliciesController`: EP-04 … EP-08; `ReferenceController`: EP-09, EP-10). Chosen over minimal APIs because `[ApiController]` gives one hook (`InvalidModelStateResponseFactory`) for every binding and JSON error, global filters apply to all POST actions, and the existing `dotnet-angular-productos` sample already uses this style.

Controllers only translate HTTP ↔ DTO. Feature services (`QuoteService`, `PolicyService`) hold the per-story logic, call the domain rules, and own the transaction. Services are registered as scoped.

JSON: `System.Text.Json`, camelCase, `JsonStringEnumConverter` (enum names are the Glossary names), `DateOnly` as `yyyy-MM-dd` (native in .NET 9), UTC timestamps as ISO 8601 with `Z`. Money is a JSON number with exactly 2 decimals (`CONTRACT-1`): `System.Text.Json` writes a `decimal` with its own scale, and `Money.Round` always returns scale 2 (see below), so `2244.00` is written as `2244.00`, not `2244`.

### Domain rules (pure functions)

```csharp
public static class Money
{
    // Half away from zero, applied once to a final amount (Assumptions: Rounding).
    // "+ 0.00m" forces scale 2, so the value always serialises with two decimals.
    public static decimal Round(decimal amount) => Math.Round(amount, 2, MidpointRounding.AwayFromZero) + 0.00m;
    public static decimal FromCents(long cents) => cents / 100m + 0.00m;
    public static long ToCents(decimal amount) => (long)(Round(amount) * 100m);
}

public static class Rating   // RATE
{
    public const decimal MinInsuredValue = 10_000m, MaxInsuredValue = 2_000_000m;
    public const decimal LoadingThreshold = 500_000m, LoadingFactor = 1.10m, MinimumPremium = 150m;

    // Throws DomainException(INSURED_VALUE_OUT_OF_RANGE) outside [10,000; 2,000,000].
    public static decimal AnnualPremium(decimal insuredValue, decimal ratePerThousand)
    {
        var amount = insuredValue / 1000m * ratePerThousand;           // RATE-1
        if (insuredValue > LoadingThreshold) amount *= LoadingFactor;  // RATE-2 (strictly greater)
        if (amount < MinimumPremium) amount = MinimumPremium;          // RATE-3
        return Money.Round(amount);                                    // RATE-4
    }
}

public static class ProRata   // PRORATA
{
    public static int TermDays(DateOnly termStart, DateOnly termEnd) => termEnd.DayNumber - termStart.DayNumber + 1;
    public static int DaysRemaining(DateOnly effective, DateOnly termEnd) => termEnd.DayNumber - effective.DayNumber + 1;

    // base × daysRemaining ÷ termDays, rounded once (PRORATA-1..4).
    public static decimal Amount(decimal baseAmount, DateOnly effective, DateOnly termStart, DateOnly termEnd)
        => Money.Round(baseAmount * DaysRemaining(effective, termEnd) / TermDays(termStart, termEnd));

    // Ordered checks PRORATA-8, -9, -10; throws the first failing DomainException.
    public static void ValidateEffectiveDate(DateOnly effective, DateOnly today, DateOnly termStart,
                                             DateOnly termEnd, DateOnly latestVersionEffective);
}

public static class Term
{
    // Start inclusive, ends the day before the same calendar date one year later.
    // 29 Feb start: AddYears(1) gives 28 Feb, minus one day gives 27 Feb (a 365-day term; see Open Points).
    public static DateOnly EndFor(DateOnly start) => start.AddYears(1).AddDays(-1);
}
```

Multiplying before dividing keeps full `decimal` precision (28 significant digits), so the single rounding at the end gives the documented results (598.36, 600.00, 164.38). `PRORATA-7` (refund ≤ premium in force) holds by construction because `daysRemaining ≤ termDays`; a guard `Math.Min` is still applied and tested.

Start date 29 February cannot occur in practice for the brief's test data, but the rule is defined: `Term.EndFor(2028-02-29)` = 2029-02-27, a 365-day term. This edge case is recorded as an open point rather than designed further.

### Status derivation (STATUS)

```csharp
public static class PolicyStatusRules
{
    public static PolicyStatus Derive(DateOnly? cancellationEffective, DateOnly termEnd, DateOnly today) =>
        cancellationEffective is { } c && c <= today ? PolicyStatus.Cancelled   // STATUS-4, first
      : termEnd < today                              ? PolicyStatus.Expired
      :                                                PolicyStatus.Active;

    public static bool IsCancellationScheduled(DateOnly? cancellationEffective, DateOnly today) =>
        cancellationEffective is { } c && c > today;                               // STATUS-5

    // EF-translatable predicates for search (R06), with today as a parameter.
    public static Expression<Func<Policy, bool>> Is(PolicyStatus status, DateOnly today) => status switch
    {
        PolicyStatus.Cancelled => p => p.CancellationEffectiveDate != null && p.CancellationEffectiveDate <= today,
        PolicyStatus.Expired   => p => (p.CancellationEffectiveDate == null || p.CancellationEffectiveDate > today) && p.TermEnd < today,
        _                      => p => (p.CancellationEffectiveDate == null || p.CancellationEffectiveDate > today) && p.TermEnd >= today,
    };
}
```

Quote status: `Issued` and `PendingReview`/`Approved` are stored; `Expired` is derived (`status is not Issued && today > ExpiresOn`) by `QuoteStatusRules.Derive`, used by EP-02 and in the issue/approve checks. A unit test asserts that the C# function and the EF predicate agree on the same fixture set.

`DateOnly` maps to SQLite `TEXT` in `yyyy-MM-dd`, so `<`, `<=` and `>=` translate to correct lexicographic comparisons.

### Clock: "today" in Europe/London

```csharp
public interface IBusinessCalendar { DateOnly Today { get; } DateTime UtcNow { get; } }

public sealed class BusinessCalendar(TimeProvider time) : IBusinessCalendar
{
    private static readonly TimeZoneInfo London = ResolveLondon();
    public DateTime UtcNow => time.GetUtcNow().UtcDateTime;
    public DateOnly Today => DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(UtcNow, London));

    private static TimeZoneInfo ResolveLondon()
    {
        try { return TimeZoneInfo.FindSystemTimeZoneById("Europe/London"); }          // IANA (Linux, Windows with ICU)
        catch (TimeZoneNotFoundException) { return TimeZoneInfo.FindSystemTimeZoneById("GMT Standard Time"); } // Windows id
    }
}
```

`TimeProvider.System` is registered in production; tests replace it with a small settable `TimeProvider` (`SettableClock`), because `FakeTimeProvider` refuses to move back in time and the tests of one class share an API host. No code calls `DateTime.Now`, `DateTime.UtcNow` or `DateOnly.FromDateTime(DateTime.Today)` directly; this is checked in review.

### Errors (NFR2)

```csharp
public enum ErrorCode { VALIDATION_FAILED, BUSINESS_NAME_REQUIRED, … , INTERNAL_ERROR }   // closed list NFR2-2

public sealed record ErrorInfo(int Status, string Title);
public static class ErrorCatalog
{
    // Single source of truth: code → HTTP status and title. type = "https://northgate.example/errors/{kebab-code}".
    public static readonly IReadOnlyDictionary<ErrorCode, ErrorInfo> All = …;
}

public sealed record FieldError(string Field, ErrorCode Code, string Message);

public sealed class DomainException : Exception
{
    public ErrorCode Code { get; }
    public string Detail { get; }
    public IReadOnlyList<FieldError> FieldErrors { get; }
    public static DomainException For(ErrorCode code, string detail);
    public static DomainException FromFields(IReadOnlyList<FieldError> errors);   // applies NFR2-3
}
```

- `DomainException.FromFields` implements `NFR2-3`: one field error → that field's own code and status; two or more → `VALIDATION_FAILED` / 400. The `errors` member is always present when field errors exist.
- `ProblemDetailsExceptionHandler : IExceptionHandler` turns a `DomainException` into `application/problem+json` with `type`, `title`, `status`, `detail`, `errorCode`, `traceId` and optional `errors` (`{ field: [{ errorCode, message }] }`). Any other exception becomes `INTERNAL_ERROR` / 500 with a generic `detail`; the exception is logged with the correlation id and never serialised (`NFR2-4`).
- `ApiBehaviorOptions.InvalidModelStateResponseFactory` maps binding and JSON errors to `VALIDATION_FAILED`. System.Text.Json reports keys like `$.insuredValue`; the factory strips `$.` and camel-cases the key, so `errors` is keyed by request field name (`NFR2-3`, `CONTRACT-4`).
- Request DTOs use nullable properties (`decimal? InsuredValue`) so that "missing" is detected by the feature validator with the exact code each spec requires, not by a generic 400.
- Unknown resources inside the contract (a quote id or policy number that does not exist) return `QUOTE_NOT_FOUND` / `POLICY_NOT_FOUND`. Routes outside the endpoint catalogue are not part of the contract and keep the framework's default 404.

Validation order is explicit per command. Each feature service runs the ordered checks listed in its spec. Field-level checks that belong to the same step are collected together and thrown once through `FromFields`, so R01 reports `businessName` and `insuredValue` together (TC T15), while R03 and R04 stop at the first failing step.

### Traceability (NFR1)

- **`CorrelationIdMiddleware`** (first in the pipeline): reads `X-Correlation-Id`; keeps it when it matches `^[A-Za-z0-9._-]{1,64}$`, otherwise generates `Guid.NewGuid().ToString()`. Sets `HttpContext.TraceIdentifier`, stores it in `RequestContext`, adds `X-Correlation-Id` to the response (via `OnStarting`, so errors carry it too) and opens a logging scope `{ CorrelationId }` (`NFR1-8`, `NFR1-9`). It never rejects or deduplicates (`NFR1-10`).
- **`AgentIdFilter`**: global `IAsyncActionFilter` that, for `POST` actions, requires `X-Agent-Id` of 1–100 characters after trimming; otherwise throws `AGENT_ID_REQUIRED` (`NFR1-11`). It runs before model binding validation and before the action, so **the agent check always comes first** in every rejection order. The specs `sbp-r03-endorsement` (R03-ENDORSE-8) and `sbp-r04-cancellation` (R04-CANCEL-6) are aligned to this: `AGENT_ID_REQUIRED` → `POLICY_NOT_FOUND` → …
- **`IRequestContext`** (scoped): `AgentId`, `CorrelationId`. Services copy both onto every movement, version and approval they create, and take `CreatedAtUtc` from `IBusinessCalendar.UtcNow` (`NFR1-1`).
- **Immutability** (`NFR1-3`), two layers:
  1. `ImmutabilityInterceptor : SaveChangesInterceptor` inspects the change tracker; any `PremiumMovement` or `PolicyVersion` entry in state `Modified` or `Deleted` throws `DomainException(MOVEMENT_IMMUTABLE)` before SQL is sent.
  2. `DatabaseInitializer` creates SQLite triggers `BEFORE UPDATE` and `BEFORE DELETE` on `PremiumMovements` and `PolicyVersions` that `RAISE(ABORT, 'MOVEMENT_IMMUTABLE')`, so raw SQL cannot alter history either.
  No endpoint updates or deletes either table.
- **Atomicity** (`NFR1-7`): each command calls `SaveChangesAsync` once; EF wraps it in a single transaction, so the policy, its version, its movement and the quote status change commit or roll back together.

### Concurrency and policy numbers

- **At most one policy per quote** (`R02-ISSUE-7`): unique index on `Policies.QuoteId`. The service checks `Quote.Status == Issued` first (normal path); if two requests race, the second `SaveChanges` fails with a unique-constraint `DbUpdateException` (SQLite error 19), which is translated to `QUOTE_ALREADY_ISSUED`. SQLite serialises writers, so the losing request sees the constraint, never a duplicate.
- **Policy number** `NGC-YYYY-NNNNNN`: a `PolicyNumberCounters(Year PK, LastValue)` row is read, incremented and saved in the same transaction as the policy insert (a new row for a new year). `LastValue` is a concurrency token, so if two requests read the same value the second save fails with `DbUpdateConcurrencyException` instead of reusing a number; the issue service retries once. A unique index on `Policies.PolicyNumber` is the backstop. Chosen over `MAX()+1` because it never reuses a number, even if a policy row were removed by hand. `YYYY` is the issue year in Europe/London.

## Data Models

```mermaid
erDiagram
    BusinessType ||--o{ Quote : rates
    Quote ||--o| Policy : "issued as (unique QuoteId)"
    Policy ||--|{ PolicyVersion : has
    Policy ||--|{ PremiumMovement : has

    BusinessType { string Code PK  string Name  decimal RatePerThousand }
    Quote {
        guid Id PK
        string BusinessName
        string BusinessTypeCode FK
        decimal InsuredValue
        decimal AnnualPremium
        date StartDate
        date TermEnd
        date CreatedOn
        date ExpiresOn
        string Status "PendingReview|Approved|Issued (Expired derived)"
        bool RequiresReview
        json ReviewReasons
        json ReviewRuleSnapshot
        string CreatedBy
        string CreatedCorrelationId
        string ApprovedBy "nullable"
        datetime ApprovedAtUtc "nullable"
        string ApprovalNote "nullable"
        string ApprovalCorrelationId "nullable"
    }
    Policy {
        int Id PK
        string PolicyNumber UK
        guid QuoteId UK
        string BusinessName
        string BusinessTypeCode
        date TermStart
        date TermEnd
        decimal CurrentInsuredValue
        decimal CurrentAnnualPremium
        date CancellationEffectiveDate "nullable"
        datetime IssuedAtUtc
    }
    PolicyVersion {
        int Id PK
        int PolicyId FK
        int VersionNumber "unique per policy"
        date EffectiveDate
        decimal InsuredValue
        decimal AnnualPremium
        datetime CreatedAtUtc
        string AgentId
        string CorrelationId
    }
    PremiumMovement {
        int Id PK "creation sequence"
        int PolicyId FK
        string Type "Issue|Endorsement|Cancellation"
        date EffectiveDate
        decimal Amount "signed"
        string Reason
        datetime CreatedAtUtc
        string AgentId
        string CorrelationId
    }
```

Notes:

- **Money storage:** SQLite has no decimal type, and EF Core's default stores `decimal` as `TEXT`, which cannot be summed or compared in SQL. A `MoneyConverter` stores every money column as `INTEGER` cents (`decimal ↔ long`, ×100). It is lossless because every stored amount is already rounded to 2 decimals, and it lets SQLite compute `SUM(Amount)` exactly.
- **Timestamps:** `DateTime` with `Kind = Utc`, not `DateTimeOffset`. The SQLite provider cannot `ORDER BY` a `DateTimeOffset`; `DateTime` is stored as sortable ISO text, which R06 (order by issue date) and NFR1-5 need.
- **Denormalised current values:** `Policy.CurrentInsuredValue` and `CurrentAnnualPremium` mirror the latest version. They are written in the same transaction as each new version, so search (R06) and history (R05) read them without a sub-query. `PolicyVersion` stays the source of truth and is immutable.
- **Movement order** (`NFR1-5`): `ORDER BY CreatedAtUtc, Id`; `Id` is the autoincrement creation sequence.
- **Premium in force** = `SUM(Amount)` over the policy's movements, rounded once (no stored total, so it cannot drift).
- **Review data** (`ReviewReasons`, `ReviewRuleSnapshot`) is stored as JSON text columns (EF Core owned types `ToJson()`); it is read only with its quote.
- **Business types** are seeded with `HasData` (Office 1.20, Retail shop 2.10, Restaurant 3.40, Workshop 4.50).

### Schema creation

`EnsureCreated()` at startup, followed by the trigger script. Chosen over migrations because the exercise has one schema version and no data to preserve; resetting is "delete `policies.db`". Migrations are the production choice and are noted in the README as a known simplification. Tests use an in-memory SQLite connection kept open for the life of the test (`DataSource=:memory:`), created the same way, so tests exercise the real SQL, constraints and triggers.

### Configuration

```json
{
  "ConnectionStrings": { "Default": "Data Source=policies.db" },
  "ReviewRule": { "GeneralThreshold": 1000000, "HighRiskThreshold": 250000, "HighRiskBusinessTypes": [ "Restaurant", "Workshop" ] }
}
```

`ReviewRuleOptions` is bound with `AddOptions<ReviewRuleOptions>().Bind(...).Validate(...).ValidateOnStart()`, so invalid values stop the API at startup (`R07-RULE-6`). The API listens on `http://localhost:5080` (`launchSettings.json`).

## Frontend Design

Angular 22 standalone application, signals for view state, reactive forms, `provideHttpClient(withInterceptors([...]))`.

```
src/app/
├── core/
│   ├── api/            quotes-api.ts  policies-api.ts  reference-api.ts   # one typed client per endpoint group
│   ├── models/         api-models.ts  problem-details.ts                  # mirror of the DTOs
│   ├── agent.service.ts                                                  # current Agent_Id (localStorage, default "agent-001")
│   └── interceptors/   context-headers.interceptor.ts  api-error.interceptor.ts
├── shared/
│   ├── error-panel/    error-panel.component.ts     # title + mapped message + traceId (NFR2-5)
│   ├── error-messages.ts                            # errorCode → user message
│   ├── apply-field-errors.ts                        # Problem Details errors → form controls (NFR2-6)
│   └── money.pipe.ts                                # always 2 decimals, EUR
└── features/
    ├── quote/      quote-form.page.ts  quote-detail.page.ts     # R01, R02 action, R07
    ├── policy/     policy.page.ts  endorse-form.ts  cancel-form.ts   # R05, R03, R04
    └── search/     search.page.ts                                # R06
```

Routes: `/quotes/new`, `/quotes/:id`, `/policies` (search), `/policies/:policyNumber`; default redirect to `/quotes/new`.

- **`contextHeadersInterceptor`** adds `X-Agent-Id` (from `AgentService`; a small selector in the header changes it) and a fresh `X-Correlation-Id` (`crypto.randomUUID()`) to every request (`CONTRACT-5`).
- **`apiErrorInterceptor`** applies `timeout(30_000)` and converts every failure into one `ApiError` type: `{ kind: 'problem', problem }` when the body is Problem Details with an `errorCode`; otherwise `{ kind: 'network' }` (status 0 or timeout) or `{ kind: 'unexpected' }` (`NFR2-7`).
- **`ErrorPanelComponent`** shows `title`, the message from `error-messages.ts` (falls back to `detail` for unknown codes) and the `traceId`. **`applyFieldErrors(form, problem)`** sets `{ server: message }` on matching controls and returns the entries that matched no control, for the general area (`NFR2-6`). Forms are never reset on error.
- **Dev proxy:** `ng serve --proxy-config proxy.conf.json` forwards `/api` to `http://localhost:5080`, so the app calls relative URLs and the API needs no CORS policy. This is simpler than CORS and is the documented Angular approach for local development.

## Correctness Properties

These invariants are checked with table-driven unit tests over many generated inputs (xUnit `[Theory]` with `MemberData`; no property-based framework, to stay in budget):

1. **Rating floor:** for every valid insured value and business type, `AnnualPremium ≥ 150.00` and has at most 2 decimals.
2. **Rating monotonic:** for a fixed business type, a larger insured value never gives a smaller premium.
3. **Loading boundary:** for every business type, `AnnualPremium(500,000.00)` equals `500 × rate` (no loading), and `AnnualPremium(500,000.01)` equals `Money.Round(500.00001 × rate × 1.10)` (loading applies).
4. **Full refund at start:** for any term and premium, `ProRata.Amount(p, termStart, termStart, termEnd) = p`.
5. **Refund bound:** for any effective date inside the term, `0 < refund ≤ premium in force`.
6. **Movements sum:** after any sequence of accepted commands, `premiumInForce = Σ movement.amount` and previous movements are unchanged (integration test).
7. **Status consistency:** `PolicyStatusRules.Derive` and the EF predicate select the same policies for every fixture and every `today` in a range.
8. **Round trip of error codes:** every `ErrorCode` value has a catalogue entry, a distinct `type`, and the HTTP status of `NFR2-2`.

## Error Handling

| Situation | Where it is caught | Response |
|---|---|---|
| Business rule or state violation | `DomainException` from a service | Problem Details with the code's status |
| Missing/invalid field (semantic) | Feature validator → `DomainException.FromFields` | 400/422 per `NFR2-3` |
| Unparseable JSON, wrong type | `InvalidModelStateResponseFactory` | 400 `VALIDATION_FAILED` with `errors` |
| Missing/invalid `X-Agent-Id` on POST | `AgentIdFilter` | 400 `AGENT_ID_REQUIRED` |
| Unique constraint on `Policies.QuoteId` | `PolicyService.IssueAsync` | 409 `QUOTE_ALREADY_ISSUED` |
| Update/delete of a movement or version | `ImmutabilityInterceptor` / trigger | 409 `MOVEMENT_IMMUTABLE` |
| Anything else | `ProblemDetailsExceptionHandler` | 500 `INTERNAL_ERROR`, generic detail, logged with correlation id |
| Network failure / timeout in the browser | `apiErrorInterceptor` | "service unreachable" message, form kept |

## Testing Strategy

| Level | Tool | Scope |
|---|---|---|
| Domain unit | xUnit | `Rating`, `ProRata`, `Term`, `PolicyStatusRules`, `QuoteStatusRules`, `ErrorCatalog`; all worked examples of `RATE` and `PRORATA-6`; correctness properties 1–5, 7, 8 |
| API integration | xUnit + `WebApplicationFactory<Program>` + in-memory SQLite + `FakeTimeProvider` | Every row of every spec's "Test cases" table that is implemented; error format; headers; immutability; concurrency of EP-04 |
| Frontend unit | Vitest (Angular CLI default) | interceptors, `applyFieldErrors`, error messages, key form components |

- **Traceability to criteria:** each test carries `[Trait("Criterion", "PRORATA-6")]` (or the spec's TC id) and a name starting with the id, e.g. `PRORATA_6a_refund_on_365_day_term_is_598_36`. The README's criterion → test matrix is generated from these traits (`dotnet test --list-tests` plus a short script, or written by hand if time runs out).
- **Fixed clock:** every integration test sets "today" explicitly through `FakeTimeProvider`, with the dates used in the specs.
- **Not tested, on purpose:** end-to-end browser tests (no Playwright in budget), visual layout, OpenAPI document, performance.

Commands: `dotnet test prueba/Northgate.Policies.sln` and, in `prueba/src/frontend`, `npx ng test --watch=false`.

## Decision Record

| # | Decision | Alternatives considered | Why |
|---|---|---|---|
| D1 | SQLite + EF Core 9, file `policies.db` | SQL Server LocalDB, PostgreSQL in Docker, EF InMemory | Zero install on any machine, real SQL with transactions, unique indexes and triggers; the reviewer runs it with `dotnet run`. InMemory provider rejected: no constraints, no transactions |
| D2 | Money as `INTEGER` cents via converter | Default `TEXT` decimal, `REAL` | `TEXT` cannot be summed in SQL; `REAL` loses cents. Cents are exact because amounts are pre-rounded |
| D3 | `EnsureCreated` + triggers | EF migrations | One schema version, no data to keep; migrations noted as production choice |
| D4 | Controllers + `[ApiController]` | Minimal APIs | One place for binding errors, global POST filter, same style as the team's sample |
| D5 | Pure static domain rules in the API project | Separate Domain project, DDD aggregates | Same testability with less ceremony in 4 hours |
| D6 | Derived `Cancelled`/`Expired` statuses | Stored status + scheduled job | No background job; status always matches "today"; required by `STATUS-7` |
| D7 | Counter table for policy numbers | `MAX()+1`, GUIDs | Readable, never reused, safe under SQLite's single writer |
| D8 | Agent check first in every rejection order; unparseable JSON rejected before resource lookup | Per-spec order | A global filter and `[ApiController]` binding run before the action; consistent and simpler. R03/R04 specs aligned. "Invalid body" in the spec test tables means semantically invalid values, which are checked after the lookup |
| D9 | Angular dev proxy instead of CORS | CORS policy for `localhost:4200` | Relative URLs, no CORS configuration, documented Angular practice |
| D10 | `DateTime` UTC for timestamps | `DateTimeOffset` | SQLite provider cannot order by `DateTimeOffset` |

## Open Points and Risks

- **29 February start date:** handled by `Term.EndFor` (ends 27 February next year), but no spec example covers it. Low risk: the 60-day start window makes it possible only in leap years.
- **Money scale:** two decimals on the wire depend on every amount passing through `Money.Round` or `Money.FromCents`. An API test asserts the raw JSON text (`"annualPremium":2244.00`) to catch regressions.
- **SQLite writer lock:** concurrent writes wait (default busy timeout 30 s, Microsoft.Data.Sqlite retries). Fine for one agent team; a server database would be the production choice.
- **Single agent role:** `X-Agent-Id` is trusted, not authenticated (Assumptions). Documented in the README.
- **Concurrent changes to one policy:** two endorsements or cancellations of the same policy at the same instant can both pass the checks; the second then hits the unique (PolicyId, VersionNumber) index or records a second movement. Not required by any spec. Production fix: an optimistic concurrency token on `Policy`, mapped to a 409.
- **Search case folding:** SQLite `lower()` only folds ASCII, so `CAFÉ` does not match `Café`. A server database with a case-insensitive collation removes this.
