# Implementation Plan

> Foundation (sbp-00-foundation) — tasks
> Each task cites the requirement ids it implements. User-story endpoints are not part of this plan, except EP-09 (needed to exercise the pipeline end to end).

- [x] 1. Solution scaffolding
  - Create `prueba/Northgate.Policies.sln`, the Web API project `prueba/src/backend/Northgate.Policies.Api` (controllers, .NET 9) and the xUnit project `prueba/tests/Northgate.Policies.Tests` referencing it
  - Add packages: `Microsoft.EntityFrameworkCore.Sqlite` (API); `Microsoft.AspNetCore.Mvc.Testing`, `Microsoft.Extensions.TimeProvider.Testing` (tests)
  - Fix the API URL to `http://localhost:5080`; remove the template sample code
  - _Requirements: CONTRACT-2, CONTRACT-6_

- [x] 2. Domain rules (pure functions)
  - [x] 2.1 `Money` (single half-up rounding, scale 2, cents conversion) and `Rating.AnnualPremium`
    - _Requirements: RATE-1..9_
  - [x] 2.2 `Term.EndFor`, `ProRata.TermDays`, `DaysRemaining`, `Amount`, `ValidateEffectiveDate`
    - _Requirements: PRORATA-1..10_
  - [x] 2.3 `PolicyStatusRules` (C# function + EF predicate) and `QuoteStatusRules`
    - _Requirements: STATUS-1..7_
  - [x] 2.4 Unit tests: every worked example of `RATE` and `PRORATA-6`, boundaries, correctness properties 1–5 and 7 of the design
    - _Requirements: RATE, PRORATA, STATUS_

- [x] 3. Error pipeline
  - [x] 3.1 `ErrorCode` (closed list), `ErrorCatalog` (status, title, type), `FieldError`, `DomainException` with `FromFields` applying the single/multiple field rule
    - _Requirements: NFR2-1, NFR2-2, NFR2-3_
  - [x] 3.2 `ProblemDetailsExceptionHandler` (DomainException → Problem Details; anything else → 500 `INTERNAL_ERROR` without leaks) and `InvalidModelStateResponseFactory` (binding/JSON errors → `VALIDATION_FAILED`, keys camelCased)
    - _Requirements: NFR2-1, NFR2-3, NFR2-4, CONTRACT-4_
  - [x] 3.3 Tests: catalogue completeness (property 8), single vs multiple field errors, 500 hides exception details
    - _Requirements: NFR2_

- [x] 4. Request context and traceability
  - [x] 4.1 `CorrelationIdMiddleware` (accept valid header or generate UUID, echo in response, logging scope, `traceId`)
    - _Requirements: NFR1-8, NFR1-9, NFR1-10_
  - [x] 4.2 `AgentIdFilter` for POST actions and scoped `RequestContext`
    - _Requirements: NFR1-11, CONTRACT-2_
  - [x] 4.3 `IBusinessCalendar` over `TimeProvider` with Europe/London
    - _Requirements: STATUS (Note), Assumptions "Today"_

- [x] 5. Persistence
  - [x] 5.1 Entities (`BusinessType`, `Quote`, `Policy`, `PolicyVersion`, `PremiumMovement`, `PolicyNumberCounter`), `AppDbContext`, money-as-cents converter, `DateTime` UTC timestamps, unique indexes, `BusinessType` seed
    - _Requirements: RATE-5, NFR1-1, NFR1-5_
  - [x] 5.2 `ImmutabilityInterceptor` and SQLite triggers created by `DatabaseInitializer` after `EnsureCreated`
    - _Requirements: NFR1-3, NFR1-4_
  - [x] 5.3 `PolicyNumberGenerator` (`NGC-YYYY-NNNNNN`, counter row in the same transaction)
    - _Requirements: R02-ISSUE-5 (shared infrastructure)_
  - [x] 5.4 Tests: update/delete of a movement is rejected by the interceptor and by the trigger; policy numbers are sequential per year
    - _Requirements: NFR1-3_

- [x] 6. EP-09 and end-to-end check
  - [x] 6.1 `ReferenceController` `GET /api/reference/business-types`
    - _Requirements: CONTRACT-6 (EP-09), R01-API-6_
  - [x] 6.2 `ApiFactory` (WebApplicationFactory + in-memory SQLite + FakeTimeProvider) and API tests: EP-09 body and two-decimal rates, `X-Correlation-Id` echoed or generated, and the full error pipeline (agent id, binding errors, domain errors, 500) through a test-only probe controller
    - _Requirements: CONTRACT-1, NFR1-8, NFR1-9_

- [x] 7. Checkpoint: `dotnet build` and `dotnet test` green; commit
