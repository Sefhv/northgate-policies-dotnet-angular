# Northgate Agent_App (Angular)

Angular 22 standalone SPA for agents: quotes, review/approval, issue, endorsement, cancellation, policy history and search.

## Run

Prerequisites: Node 24 and Angular CLI 22. The Policy_API must be running on `http://localhost:5080`.

```powershell
npm.cmd install
ng.cmd serve          # http://localhost:4200, proxy.conf.json forwards /api to http://localhost:5080
```

The app calls only relative `/api/...` URLs. In development the dev-server proxy (`proxy.conf.json`, wired in `angular.json` → `serve.options.proxyConfig`) forwards them to the API, so no CORS is needed.

The agent id sent in `X-Agent-Id` is chosen in the header (default `agent-001`, stored in `localStorage`). There is no authentication.

## Build and test

```powershell
ng.cmd build
ng.cmd test --watch=false   # Vitest
```

Unit tests are `*.spec.ts` files next to the code they test.

## Structure

```
src/app/
├── core/
│   ├── models/         api-models.ts, problem-details.ts (ApiError, closed Error_Code list)
│   ├── api/            quotes-api.ts (EP-01..03), policies-api.ts (EP-04..08), reference-api.ts (EP-09, EP-10)
│   ├── interceptors/   context-headers (X-Agent-Id, X-Correlation-Id), api-error (30 s timeout, ApiError)
│   └── agent.service.ts
├── shared/             error-messages, error-panel, apply-field-errors, field-error, money pipe, London dates
└── features/
    ├── quote/          /quotes/new (form), /quotes/:id (detail, approve, issue)
    ├── policy/         /policies/:policyNumber (history, endorse form, cancel form)
    └── search/         /policies (search, status filter, pager)
```

"Today" in the UI is computed in `Europe/London` and is only used to enable actions and pick default dates. The Policy_API remains authoritative for every rule.
