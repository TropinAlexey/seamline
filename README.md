<img src="docs/seamline-icon.png" alt="seamline" width="96" align="left" />

# Seamline
_mini SaaS CTRM demo project_

[![CI](https://github.com/TropinAlexey/seamline/actions/workflows/ci.yml/badge.svg?branch=main&event=push)](https://github.com/TropinAlexey/seamline/actions/workflows/ci.yml)
[![Deploy](https://github.com/TropinAlexey/seamline/actions/workflows/deploy.yml/badge.svg?branch=main&event=push)](https://github.com/TropinAlexey/seamline/actions/workflows/deploy.yml)
![.NET 10](https://img.shields.io/badge/.NET-10-512BD4?logo=dotnet&logoColor=white)
![PostgreSQL](https://img.shields.io/badge/PostgreSQL-17.5-336791?logo=postgresql&logoColor=white)
![RabbitMQ](https://img.shields.io/badge/RabbitMQ-FF6600?logo=rabbitmq&logoColor=white)
![MassTransit](https://img.shields.io/badge/MassTransit-8.5.10-2C2C2C)
![Hangfire](https://img.shields.io/badge/Hangfire-1.8-5E3F71)
![Docker](https://img.shields.io/badge/Docker-2496ED?logo=docker&logoColor=white)
![Kubernetes](https://img.shields.io/badge/Kubernetes-326CE5?logo=kubernetes&logoColor=white)
![Helm](https://img.shields.io/badge/Helm-0F1689?logo=helm&logoColor=white)
![Terraform](https://img.shields.io/badge/Terraform-844FBA?logo=terraform&logoColor=white)
![AWS](https://img.shields.io/badge/AWS-ECS%20%7C%20RDS%20%7C%20ECR-FF9900?logo=amazonwebservices&logoColor=white)
![Azure](https://img.shields.io/badge/Azure-Container%20Apps%20%7C%20Service%20Bus-0078D4?logo=microsoftazure&logoColor=white)
![Bicep](https://img.shields.io/badge/Bicep-0078D4?logo=microsoftazure&logoColor=white)
![OpenTelemetry](https://img.shields.io/badge/OpenTelemetry-3B348B?logo=opentelemetry&logoColor=white)
![Prometheus](https://img.shields.io/badge/Prometheus-E6522C?logo=prometheus&logoColor=white)
![Grafana](https://img.shields.io/badge/Grafana-F46800?logo=grafana&logoColor=white)

<br clear="left"/>

Multi-tenant commodity trading & risk platform on .NET 10: an ETRM core
for power and gas forwards plus physical CTRM processes for **coal
cargoes** (vessel nomination, B/L quantity within a tolerance, quality-
adjusted provisional and final invoices), fixed-price or **index-priced**
(average of daily fixings plus a premium, with fixed vs unfixed exposure),
and **gas storage** (capacity and daily rates, an append-only movement
ledger, stock at weighted average cost valued in the EOD run). See the
[CTRM gap analysis](docs/ctrm-gap-analysis.md).
Modular monolith with boundaries enforced in CI, two services extracted on
purpose, four deploy targets (docker compose, local k8s via Helm, AWS ECS
via Terraform, Azure Container Apps via Bicep).

**Phases 1–7 complete** (Phase 6: web UI, Phase 7: CTRM processes).
362 .NET tests plus web unit and E2E suites, 43 ADRs, one pipeline to both
clouds.

> Simplified for demonstration; not a compliant REMIT implementation.
> Clean-room implementation. No code, schemas, or business rules from any
> employer or commercial CTRM product.

## Running locally

Two options: **docker compose** (below) for quick dev, or **[k3d + Helm](#local-kubernetes-k3s)**
for a single-node Kubernetes demo (probes, migration Job, observability pipeline —
not production-ready, see [known limitations](#known-limitations)).

```bash
# Full stack (all services, including the web UI on :8081):
docker compose up -d            # after pulling this change on an existing setup: `docker compose down` first —
                                # the compose network now has a fixed subnet (volumes are kept)
dotnet run tools/seed/seed.cs   # optional demo data for both tenants, via the API

# Or individual processes against a local Postgres + RabbitMQ:
docker compose up -d postgres rabbitmq acer-stub
dotnet run --project src/Seamline.Api                # migrates every module's schema on startup
dotnet run --project src/Seamline.Valuation.Worker    # optional — EOD MtM + curve import
dotnet run --project src/Seamline.Reporting.Worker    # optional — EOD REMIT batch

# Build and test:
dotnet build SeamlineCtrm.sln
dotnet test SeamlineCtrm.sln
```

Once running, these are available on localhost:

| Service | URL | Notes |
|---|---|---|
| Web UI | http://localhost:8081 | SPA + same-origin proxy, API under `/api` ([Web UI](#web-ui)) |
| API | http://localhost:5000 | All endpoints ([see API table](#api)) |
| Health check | http://localhost:5000/health | 200/503 for load balancers |
| Health detail | http://localhost:5000/health/detail | Per-check JSON (status, latency) |
| Hangfire (valuation) | http://localhost:8082/hangfire | Development only — run `eod-valuation` / `curve-import` now |
| Hangfire (reporting) | http://localhost:8083/hangfire | Development only — run `remit-reporting` now |
| Grafana | http://localhost:3000 | Anonymous viewer, admin/admin |
| Prometheus | http://localhost:9090 | Raw metrics query UI |
| OTel Collector | http://localhost:4317 (gRPC), :4318 (HTTP) | OTLP receiver |
| RabbitMQ Management | http://localhost:15672 | guest / guest |
| PostgreSQL | localhost:5432 | seamline / seamline |

`POST /auth/login` with `{"tenantId": "11111111-1111-1111-1111-111111111111",
"login": "trader", "password": "Demo-Password-123!"}` (or `risk`/`backoffice`
for the MO/BO demo users) returns a JWT — every other endpoint requires
`Authorization: Bearer <token>`. See [ADR-0013](docs/adr/0013-identity-custom-jwt-auth.md).

Curve import ([ADR-0018](docs/adr/0018-curve-import.md)) uses a synthetic
price source by default — no configuration needed. To opt a commodity into
a real source, add the keys to `appsettings.json` (or
`appsettings.Development.json` / environment variables / `dotnet user-secrets`):

```jsonc
// appsettings.Development.json
{
  "MarketData": {
    "CurveImport": {
      "Sources": { "POWER": "EntsoE" },   // or "GAS": "Eia"
      "EntsoE":  { "ApiToken": "<free ENTSO-E Transparency Platform token>" },
      "Eia":     { "ApiKey":   "<free EIA Open Data API key>" }
    }
  }
}
```

## Web UI

A thin React client whose only job is to make the backend visible: the
trade state machine, the four-eyes saga resolving a `202 Accepted`, role
gating, and tenant isolation ([ADR-0030](docs/adr/0030-web-ui.md)). It
contains no business logic and does no arithmetic on money or volume —
every notional and total comes from the server; `web/src/format/` only
formats.

![Trade detail: a limit breach approved by risk, then amended — version history with the field diff and the REMIT New/Modify reports acknowledged by the ACER stub](docs/images/web-ui-trade-detail.png)

![Stress scenarios: total MTM per scenario against the base from the same EOD run](docs/images/web-ui-stress.png)

![Coal cargo: tolerance band and laycan, vessel, bill of lading and certificate; the provisional invoice at loading and the quality-adjusted final with its balance](docs/images/web-ui-coal-cargo.png)

![Index-priced coal: 10 of 23 pricing days fixed, the expected price against the forward, and the fixed vs unfixed quantity](docs/images/web-ui-formula-pricing.png)

![Gas storage: fill against capacity, WACOG and cost of stock, and the append-only movement ledger](docs/images/web-ui-gas-storage.png)

```bash
docker compose up -d                 # includes the `web` service
dotnet run tools/seed/seed.cs        # counterparties, curve points, trades in every state
open http://localhost:8081

# Frontend development against the composed API:
cd web && npm ci && npm run dev      # http://localhost:5173, proxies /api → :5000
npm test && npm run lint             # unit tests (Vitest), lint
npm run e2e                          # Playwright, against the running compose stack
```

Demo accounts — password `Demo-Password-123!` for all of them, one-click
fill on the login page:

| Tenant | Id | Logins |
|---|---|---|
| A — Alder Energy | `11111111-1111-1111-1111-111111111111` | `trader` (FO), `risk` (MO), `backoffice` (BO) |
| B — Birch Power | `22222222-2222-2222-2222-222222222222` | `trader` (FO), `risk` (MO), `backoffice` (BO) |

**Five-minute tour:**

1. Log in as `trader` in tenant A → the blotter. **New trade**: GAS,
   2031-12 (no curve published that far out, so exposure is the full
   notional), Buy 4 000 @ 30, counterparty *Pebble Trading* (limit 50 000)
   → **Create & submit** → *Pending risk approval*.
2. The trade page shows the state diagram with `CreditPending` lit and a
   countdown — the saga auto-rejects after 5 minutes.
3. **Log out**, log in as `risk` (same tenant), open
   **Approvals**, **Approve**. The API answers `202`; the row shows
   *Processing via saga…* until the consumer activates the trade. The
   history entry names `risk` as the approver.
4. Back as `trader`: **Amend** the active trade (new version, field diff in
   the history), then **Deliver**.
5. Log in as `backoffice` → **Invoices**: Settlement issued one from the
   `TradeDelivered` event.
6. **Switch tenant** → log in as `trader` in tenant B: a different, smaller
   blotter. Same logins, disjoint data — the EF Core query filter and
   PostgreSQL RLS both scope every query by the JWT's tenant.
7. As `risk`: **Market data** → publish a new price for a month you hold →
   **Positions & MTM** shows the live MtM move (computed by the API, not the
   browser). Open http://localhost:8082/hangfire and trigger
   **eod-valuation**: the **EOD snapshot** tab and **Stress** fill in, both
   from one run id. **Audit trail** shows every lifecycle event, including
   who approved.
8. As `backoffice` in tenant A: **Shipments** lists the seeded coal
   cargoes. The settled one shows the worked example of
   [spec 01](docs/specs/01-coal-cargo.md): B/L 78,500 t against a
   75,000 t ±10% contract, provisional invoice 8,635,000.00, final
   8,519,864.05 after the NAR adjustment, balance −115,135.95. Open the
   one awaiting nomination and take it through **Nominate vessel** →
   **Record loading** (this delivers the trade) → **Record certificate**.
9. The index-priced coal trade (Buy COAL 2027-03 at the March average of
   `COAL-IDX` plus 1.5000) shows the worked example of
   [spec 03](docs/specs/03-formula-pricing.md) in its **Pricing** panel:
   10 of 23 days fixed, expected price 106.7174, 32,608.696 t fixed. On
   **Positions & MTM** it is listed under *Index-priced trades* with MtM
   −53,804.35, carried by the fixed share only. As `risk`, publish more
   fixings in **Market data → Index fixings**; once all 23 days are in, back
   office confirms the final price with **Fix price**.
10. **Storage** shows *Demo Storage North* with the worked example of
    [spec 02](docs/specs/02-gas-storage.md): 40,000 MWh injected at 28 and
    20,000 MWh at 31 blend to a WACOG of 29.0000; 15,000 MWh withdrawn
    leaves 45,000 MWh at 29.0000, a cost of stock of 1,305,000.00. As
    `backoffice`, record more injections or withdrawals; the daily rates,
    the capacity and the stock are enforced by the server. After an EOD run
    the card shows the stock's unrealized P&L against the GAS curve.

The OpenAPI document is generated on every API build into
`web/openapi/seamline.json` and committed; the TypeScript client types are
generated from it (`npm run generate:api`), and CI fails if either is stale.

## Quick demo: trade lifecycle in 5 requests

Once the stack is running (`docker compose up -d`), paste these into a terminal.
The flow: login → create counterparty → book a trade → submit it → check MtM position.

```bash
# 1. Login as front-office trader — grab the JWT
TOKEN=$(curl -s http://localhost:5000/auth/login \
  -H 'Content-Type: application/json' \
  -d '{"tenantId":"11111111-1111-1111-1111-111111111111","login":"trader","password":"Demo-Password-123!"}' \
  | jq -r '.token')
```

```bash
# 2. Create a counterparty with a 500 000 € credit limit
CP_ID=$(curl -s http://localhost:5000/counterparties/ \
  -H "Authorization: Bearer $TOKEN" -H 'Content-Type: application/json' \
  -d '{"name":"EnergyTrader GmbH","creditLimit":500000}' \
  | jq -r '.id')

# → 201  {"id":"<guid>","name":"EnergyTrader GmbH","creditLimit":500000}
```

```bash
# 3. Book a power forward: buy 100 MWh for Jan 2027 at 85 €/MWh
TRADE_ID=$(curl -s http://localhost:5000/trades/ \
  -H "Authorization: Bearer $TOKEN" -H 'Content-Type: application/json' \
  -d "{\"commodityCode\":\"POWER\",\"deliveryPeriod\":\"2027-01\",\"direction\":\"Buy\",\"volume\":100,\"price\":85,\"counterpartyId\":\"$CP_ID\"}" \
  | jq -r '.id')

# → 201  {"id":"<guid>"}
```

```bash
# 4. Submit the trade — triggers credit check, auto-activates if within limit
curl -s http://localhost:5000/trades/$TRADE_ID/submit \
  -X POST -H "Authorization: Bearer $TOKEN" | jq .

# → 200  {"id":"<guid>","state":"Active","outcome":"Reserved"}
#   (state is "CreditPending" if the notional exceeds the limit —
#    a MO user would then POST /trades/{id}/approve)
```

```bash
# 5. Check positions — the trade is now a live position with mark-to-market
curl -s http://localhost:5000/positions \
  -H "Authorization: Bearer $TOKEN" | jq .

# → 200  {"items":[{"commodityCode":"POWER","deliveryPeriod":"2027-01",
#          "netVolume":100,"weightedAvgPrice":85,"markPrice":87.50,"mtmAmount":250}],
#         "totalMtm":250}
#   markPrice comes from the curve; MtM = (87.50 − 85) × 100 = 250 €, computed and
#   rounded server-side (markPrice/mtmAmount are null until a curve point exists)
```

> **What happened behind the scenes:** the `Submit` call reserved credit against
> the counterparty's limit, activated the trade, and published a `TradeActivated`
> integration event over MassTransit. The Audit module consumed that event and
> wrote an append-only `audit_event` row (RLS-protected per tenant). The
> Valuation Worker's next EOD run will snapshot every position's MtM and compute
> stress scenarios (±10% flat shock, ±25% commodity-specific shock).

## Architecture

```mermaid
graph TB
    subgraph api["Seamline.Api — modular monolith"]
        TRD["Trading\ntrade capture + lifecycle,\ncargo shipments"]
        REF["Reference\ncounterparties, commodities"]
        RSK["Risk\npositions, credit exposure"]
        MKT["MarketData\nforward curves"]
        STL["Settlement\ninvoices"]
        INV["Inventory\ngas storage, WACOG"]
        AUD["Audit\nappend-only event log"]
        IDN["Identity\nJWT auth, Front/Middle/Back Office"]
    end

    subgraph workers["Separate processes, same database"]
        VAL["Valuation.Worker\nEOD MtM + curve import"]
        RPT["Reporting.Worker\nEOD REMIT batch"]
    end

    TRD -- "TradeActivated\nTradeAmended\nTradePriceFixed" --> RSK
    TRD -- "TradeDelivered\nCargoQualityCertified\nTradePriceFixed" --> STL
    TRD -- "every lifecycle\nand cargo event" --> AUD
    TRD -. "ICounterpartyDirectory\nICommodityDirectory" .-> REF
    TRD -. "IFormulaPricingService" .-> RSK
    TRD -. "IIndexFixingDirectory" .-> MKT
    RSK -. "ICurvePointDirectory\nIIndexFixingDirectory" .-> MKT
    RSK -. "IInventoryDirectory" .-> INV

    VAL --> RSK
    VAL --> MKT
    RPT --> TRD
    RPT -- "HTTP" --> ACER["AcerStub\nstub regulator"]

    PG[("PostgreSQL\nschema per module\nRLS + tenant_id")]
    RMQ{{"RabbitMQ"}}

    TRD --> RMQ
    RMQ --> RSK
    RMQ --> STL
    RMQ --> AUD
```

- Solid arrows = MassTransit integration events (via RabbitMQ). Dotted = in-process query interfaces (DI).
- Module boundaries enforced by [85 architecture tests](#testing-strategy) in CI, not by convention.
- Multi-tenant: shared schema + `tenant_id` global filter + PostgreSQL RLS, tenant claim in JWT.
- Transactional outbox ([ADR-0004](docs/adr/0004-transactional-outbox.md)): events written in the same DB transaction as business data — no dual-write risk. Endpoints use the bus outbox, Trading's consumers and the saga the consumer outbox ([ADR-0042](docs/adr/0042-consumer-outbox-for-trading-endpoints.md)), so an event never outlives a write that failed.
- Credit-limit concurrency: `pg_advisory_xact_lock` per counterparty serializes concurrent trade submissions so two traders cannot silently double-breach a limit ([ADR-0027](docs/adr/0027-credit-reservation-concurrency.md)).
- Hangfire schedules EOD jobs in both workers, each in its own schema (`hangfire_valuation`, `hangfire_reporting`) — see [ADR-0003](docs/adr/0003-hangfire-vs-masstransit-scheduling.md).
- CI/CD: one GitHub Actions pipeline deploys to both clouds via OIDC — no stored credentials ([ADR-0024](docs/adr/0024-github-actions-federation.md)).

Each module is two projects — `Seamline.Modules.<Name>` (implementation,
`internal` types) and `Seamline.Modules.<Name>.Contracts` (public DTOs,
query interfaces, integration events). A module's implementation can never
reference another module's implementation — enforced by architecture tests
in CI, not by convention.

Two components are extracted from the monolith on purpose:
`Valuation.Worker` (end-of-day MtM) and `Reporting.Worker` (simplified
REMIT submission). Both share the same PostgreSQL database — this is
service-based architecture, not database-per-service. Each is a second
composition root hosting the same module code. See
[ADR-0001](docs/adr/0001-modular-monolith.md)/[ADR-0002](docs/adr/0002-service-extraction-criteria.md)
for extraction criteria, [ADR-0014](docs/adr/0014-valuation-worker.md)/[ADR-0015](docs/adr/0015-reporting-worker.md)
for what each worker computes.

## Scope boundaries

Implemented today:

- Physical forwards only. Power and gas are flow commodities; coal is a
  cargo commodity (below). No options.
- Commodities are master data ([ADR-0033](docs/adr/0033-commodity-master-data.md)):
  each has a unit (MWh or tonne) and a delivery model (flow or cargo).
  A trade on an unknown commodity is rejected. One currency, EUR.
- Monthly delivery periods for positions, curves and valuation. A coal
  cargo's laycan dates and an index trade's pricing window sit inside its
  month.
- Mark-to-market: `(forward_price − trade_price) × volume`. Flat monthly
  curve points — no interpolation, shaping, or cascading.
- No VaR. Stress scenarios instead ([ADR-0016](docs/adr/0016-stress-scenarios.md)):
  a flat ±10% shock across every curve, and a sharper ±25% shock isolated
  to a position's own commodity — fixed magnitudes, not user-configurable.
- REMIT: simplified XML against `Seamline.AcerStub`, a stub regulator
  endpoint — not a compliant REMIT/ACER implementation. See
  [ADR-0015](docs/adr/0015-reporting-worker.md).
- Auth ([ADR-0013](docs/adr/0013-identity-custom-jwt-auth.md)): JWT signing
  key lives in `appsettings.json` as a static dev-only secret, not a real
  secrets store — fine for a local/demo project, explicitly not a
  production posture. Three demo users (one per FO/MO/BO role) are seeded
  by `Identity` migrations with a documented password
  (`Demo-Password-123!`) for each of the two demo tenants.
- Coal cargoes ([spec 01](docs/specs/01-coal-cargo.md),
  [ADR-0034](docs/adr/0034-coal-cargo-logistics.md),
  [ADR-0037](docs/adr/0037-shipment-lives-in-trading.md)):
  - FOB only, one cargo per trade;
  - vessel nomination inside the laycan;
  - the B/L quantity must sit within the contract tolerance, and recording
    it delivers the trade;
  - the quality certificate adjusts the price pro rata to calorific value
    and settles the provisional invoice with a final one;
  - no freight, demurrage, part-cargoes or claims workflow. Coal is not a
    REMIT product and is never reported.
- Formula pricing for coal ([spec 03](docs/specs/03-formula-pricing.md),
  [ADR-0035](docs/adr/0035-formula-pricing.md),
  [ADR-0038](docs/adr/0038-price-fixing-is-confirmed-in-trading.md)):
  - the average of a synthetic index (`COAL-IDX`) over a pricing window,
    plus a premium; pricing days are weekdays (no holiday calendar);
  - daily fixings are append-only and never corrected: the daily curve
    import publishes a deterministic synthetic value, and middle office can
    publish any weekday by hand;
  - Risk computes the expected price, fixed vs unfixed quantity, and MtM and
    stress per trade (only the fixed share carries price risk);
  - once every day has fixed, back office confirms the final price, which
    feeds the final invoice; the provisional invoice uses the expected price
    of the loading day;
  - power and gas stay fixed-price (REMIT's price-formula fields are not
    modelled).
- Gas storage ([spec 02](docs/specs/02-gas-storage.md),
  [ADR-0036](docs/adr/0036-gas-storage-inventory.md),
  [ADR-0040](docs/adr/0040-inventory-publishes-no-events.md)):
  - storage contracts with capacity and daily injection and withdrawal
    rates; inventory never goes negative;
  - an append-only movement ledger, which is also storage's audit record
    (Inventory publishes no events);
  - stock at weighted average cost (the same rule as a position's cost
    basis), kept to 12 dp and shown to 4 dp;
  - the EOD run values stock against the curve point of the run's month,
    shown on the Storage page and never summed with positions;
  - no capacity trading, nominations, ratchets, realized P&L on
    withdrawals or REMIT reporting of storage.

## API

All endpoints require `Authorization: Bearer <token>` unless noted. "Any"
means any authenticated role. The OpenAPI document is committed at
[`web/openapi/seamline.json`](web/openapi/seamline.json) and also served at
`/openapi/v1.json` in development mode. Errors are `{ "error": "..." }`:
400 for invalid input, 409 when the trade's state does not allow the
transition.

| Method | Path | Role | Description |
|---|---|---|---|
| `POST` | `/auth/login` | anonymous | Returns JWT (rate-limited per client IP) |
| `GET` | `/counterparties` | any | List counterparties (by name) |
| `GET` | `/counterparties/{id}` | any | One counterparty |
| `POST` | `/counterparties` | any | Create counterparty |
| `GET` | `/commodities` | any | Commodity master data: unit, delivery model, contract quality |
| `POST` | `/commodities` | MO | Create a commodity (409 on a duplicate code) |
| `PUT` | `/commodities/{code}/quality-spec` | MO | Change a cargo commodity's contract quality (409 on a flow commodity) |
| `GET` | `/trades` | any | Blotter: `?state=&commodity=&period=&page=&pageSize=` → `{ items, total }` |
| `GET` | `/trades/{id}` | any | Trade with notional, version, last change |
| `GET` | `/trades/{id}/history` | any | Every version, oldest first |
| `GET` | `/trades/{id}/remit-reports` | any | Acknowledged REMIT submissions |
| `POST` | `/trades` | FO | Create trade (draft) |
| `POST` | `/trades/{id}/submit` | FO | Submit draft → credit check → `Active` or `CreditPending` |
| `POST` | `/trades/{id}/approve` | MO | Approve credit-pending trade (`202`, applied by the saga) |
| `POST` | `/trades/{id}/reject` | MO | Reject credit-pending trade (`202`, applied by the saga) |
| `POST` | `/trades/{id}/amend` | FO | Amend active trade (new version) |
| `POST` | `/trades/{id}/deliver` | FO | Mark trade as delivered |
| `POST` | `/trades/{id}/cancel` | FO | Cancel trade (`202` from `CreditPending`) |
| `GET` | `/trades/{id}/pricing` | any | Index-priced trade: k of N days fixed, average fixing, forward, expected price, fixed/unfixed quantity, final price |
| `POST` | `/trades/{id}/fix-price` | BO | Confirm the final price once every pricing day has fixed (409 before) |
| `GET` | `/positions` | any | Open positions with live MtM (server-computed) → `{ items, totalMtm }` |
| `GET` | `/pricing-exposure` | FO, MO | Open index-priced trades, valued per trade: fixed/unfixed quantity, expected price, MtM |
| `GET` | `/valuations/latest` | any | Latest EOD valuation run → `{ runId, runAt, items, totalMtm }` |
| `GET` | `/stress-results/latest` | MO, BO | Latest run's stress scenarios with base MtM from the same run |
| `GET` | `/counterparties/{id}/exposure` | FO, MO | Credit limit and current exposure (same calculation as the credit check) |
| `GET` | `/invoices` | BO | Settlement invoices (`?tradeId=`): kind (Standard / Provisional / Final), quantity, unit price, amount, balance |
| `GET` | `/shipments` | any | Cargo trades and where each shipment stands, including those awaiting nomination |
| `GET` | `/shipments/{tradeId}` | any | One shipment with the server-computed tolerance band; `/history` for its versions |
| `POST` | `/shipments/{tradeId}/nominate` | BO | Nominate a vessel (ETA inside the laycan) |
| `POST` | `/shipments/{tradeId}/load` | BO | Record the B/L; delivers the trade in the same transaction (409 outside the tolerance) |
| `POST` | `/shipments/{tradeId}/certify` | BO | Record the quality certificate; inside the limits it triggers the final invoice |
| `GET` | `/audit-events` | MO, BO | Audit trail, newest first: `?entityId=&page=&pageSize=` |
| `GET` | `/curve-points` | any | Forward curve points |
| `POST` | `/curve-points` | MO | Upsert curve point |
| `GET` | `/storage-contracts` | any | Storage contracts with stock, WACOG, fill and cost of stock |
| `POST` | `/storage-contracts` | BO | Register a storage contract (a flow commodity in MWh) |
| `POST` | `/storage-contracts/{id}/injections` | BO | Inject gas (409 above the daily rate or the capacity) |
| `POST` | `/storage-contracts/{id}/withdrawals` | BO | Withdraw gas at the current WACOG (409 above the daily rate or the stock) |
| `GET` | `/storage-contracts/{id}/movements` | any | The append-only movement ledger |
| `GET` | `/inventory/valuations/latest` | MO, BO | Stock valued in the latest EOD run: unrealized P&L against the curve |
| `GET` | `/indices` | any | Price indices formula trades can average |
| `GET` | `/indices/{code}/fixings` | any | Daily fixings (`?from=&to=`) |
| `POST` | `/indices/{code}/fixings` | MO | Publish a fixing (weekdays only; 409 if the day already has one) |
| `GET` | `/health` | anonymous | Aggregate health (200/503) |
| `GET` | `/health/detail` | anonymous | Per-check JSON (status, latency) |

## Testing strategy

362 .NET tests across three layers, plus the web client's own unit and
end-to-end suites:

| Layer | Count | What it covers |
|---|---|---|
| Unit (Trading, Risk, Settlement, Inventory, Identity, MarketData) | 159 | Domain logic: trade state machine, MtM calculation and the position cost basis (blending on either side, flipping through zero), credit reservation, saga transitions (including the approver carried through the saga), password hashing, curve import, cargo tolerance band edges, laycan, quality limits, formula pricing (pricing days, expected price, MtM and stress of the fixed share to the cent, negative premium, a sell trade, index-trade booking, amend and fixing rules), final invoices (fixed and formula price), the synthetic fixing series, storage WACOG (spec 02's worked example, emptying and refilling, 12 dp kept and 4 dp shown) and every rate, capacity and stock limit at its edge |
| Architecture | 85 | Module boundaries, no cross-schema FKs, no cloud SDK in modules, decimal-only money, internal-by-default, MassTransit version pin, no MediatR, explicit rounding, EF Core defaults convention, saga placement, only Trading publishes (the one outbox) |
| Integration | 118 | Full HTTP pipeline per module: auth → endpoint → EF Core → Postgres (Testcontainers), MassTransit consumers, transactional outbox delivery, credit-limit concurrency, append-only grants, RLS tenant isolation; blotter/history/exposure/valuation/stress/audit read models, 409 for invalid transitions, role denial (403) per endpoint, per-IP login rate limiting (trusted proxy, unconfigured, two-hop with a forged entry), reservation release on delivery, reject and cancel, move on amend, one EOD run id across valuation and stress, commodity master data (roles, duplicates, quality spec rules, unknown commodity on a trade, RLS), coal cargo (the spec's worked example to the cent, out-of-tolerance B/L, quality rejection, booking and nomination rules, audit, no REMIT for coal), formula pricing (spec 03's worked example from fixings through EOD valuation and stress to the final invoice, fixing before loading, a certificate and a fixing at the same moment, a sell trade, booking and submit rules, append-only fixings, roles, the daily synthetic fixing import), gas storage (spec 02's worked example to the withdrawal cost and the EOD unrealized P&L, limits as 409 with their reason, two injections at the same moment, a failed ledger insert leaves the balance, roles, tenant isolation and RLS on every storage table, no valuation without a curve point, no stale P&L after the storage empties), consumer-side atomicity (a saga decision whose write fails publishes nothing) |
| Web unit (Vitest) | 29 | JWT decoding, money/date formatting, the allowed-actions table (state × role), history diff, nav role gating |
| Web E2E (Playwright) | 15 | Against the full compose stack: create/submit within limit, breach → MO approve via the saga, MO reject, amend with diff, deliver → BO invoice, tenant isolation, BO role gating, FO role gating, curve change → live MtM change, deep-link reload, commodity units, coal cargo end to end (nominate, load, certify, provisional and final invoices), no Deliver button on a cargo, index-priced coal (fixings published on the Market data page, k-of-N progress, back office fixes the final price), gas storage (spec 02's worked example: injections blend the WACOG, withdrawals keep it, cost of stock and each day's withdrawal cost, a rate breach refused) |

CI (`.github/workflows/ci.yml`) runs four jobs: `build-and-test` (all .NET
tests), `api-contract` (fails if the committed OpenAPI document is stale),
`web` (lint, format, typecheck, unit tests, build, and a check that the
generated TS client matches the OpenAPI document) and `e2e` (compose +
seed + Playwright, on pushes to `main`).

Integration tests never wait on a clock. The test host starts only after
the bus has, and a test awaits the consumer it depends on, for example
`factory.Bus.Consumed<TradeActivatedConsumer, TradeActivated>(…)`, before
reading the result once. The only timeout is a hang guard
([ADR-0039](docs/adr/0039-integration-tests-wait-for-consumers.md)).

**What's deliberately not covered:** no contract tests between modules
(arch tests enforce the boundary; contracts are DTOs with no logic to test);
saga timeout paths are unit-tested with MassTransit's test harness, not in
integration or E2E (a 5-minute `Schedule<>` is a time concern, not an HTTP
one — it was verified once by hand against the compose stack).

<details><summary>Example: what an architecture test looks like</summary>

```csharp
[Theory]
[MemberData(nameof(Modules))]
public void Module_implementation_must_not_depend_on_another_modules_implementation(string moduleName)
{
    var assembly = Assembly.Load($"Seamline.Modules.{moduleName}");

    var otherModuleImplNamespaces = ModuleNames
        .Where(name => name != moduleName)
        .Select(name => $"Seamline.Modules.{name}.Internal")
        .ToArray();

    var result = Types.InAssembly(assembly)
        .Should()
        .NotHaveDependencyOnAny(otherModuleImplNamespaces)
        .GetResult();

    Assert.True(result.IsSuccessful,
        $"{moduleName} depends directly on another module's implementation: " +
        string.Join(", ", result.FailingTypeNames ?? []));
}
```
_(verbatim from `tests/Seamline.ArchTests/ModuleBoundaryTests.cs`)_

That's one of twelve rules enforced on every build:

| Rule | Where it's stated |
|---|---|
| A module's implementation never depends on another module's implementation | `CLAUDE.md` |
| A `.Contracts` assembly never depends on any implementation | `CLAUDE.md` |
| A `.Contracts` assembly depends on nothing but `SharedKernel` | `CLAUDE.md` |
| Money and volume fields are never `double`/`float` | `CLAUDE.md`, [ADR-0007](docs/adr/0007-decimal-rounding.md) |
| An implementation assembly exposes nothing public beyond its DI/endpoint composition root | `CLAUDE.md` |
| No migration adds a foreign key across module schemas | `CLAUDE.md` |
| No module or `.Contracts` assembly references `AWSSDK.*` or `Azure.*` packages | [ADR-0021](docs/adr/0021-portability-enforced-in-ci.md) |
| MassTransit pinned to 8.5.10 — no 9.x (commercial license) | [ADR-0009](docs/adr/0009-masstransit-version-pin.md) |
| No MediatR in any project | `CLAUDE.md` |
| `Math.Round` always specifies `MidpointRounding` | [ADR-0007](docs/adr/0007-decimal-rounding.md) |
| `HasDefaultValueSql`/`HasDefaultValue` paired with `ValueGeneratedNever()` | `CLAUDE.md` |
| Saga types live in owning module's impl assembly, not in Contracts or hosts | [ADR-0008](docs/adr/0008-saga-placement-and-ownership.md) |

The cross-schema FK test runs each migration's `Up()` against a real
`MigrationBuilder` and inspects the resulting operations — including foreign
keys declared inline inside `CreateTable`, which don't show up as a
top-level operation.

</details>

## Load testing

`scripts/load-test.sh` exercises the full trade lifecycle across multiple
tenants concurrently: counterparty → trade → submit → credit check →
approve/reject → amend → deliver → invoice, with mid-run EOD curve repricing
and cross-tenant isolation verification.

```bash
# quick check (~10s, 300 trades)
docker compose up -d && ./scripts/load-test.sh

# staircase to saturation (~20 min, 18K trades) — open Grafana at localhost:3000
docker compose up -d && ./scripts/load-test.sh --ramp

# scale up: 10 tenants, 500 trades each, concurrency 40
docker compose up -d && ./scripts/load-test.sh --tenants 10 --trades 500 --concurrency 40

# CI smoke (1 trade, exits non-zero on failure)
./scripts/load-test.sh --smoke
```

Prerequisites: `curl`, `psql`, `python3`. On Windows use WSL.

`--ramp` runs a four-phase staircase with 15s cooldowns between phases
so Grafana renders clean steps:

| Phase | Trades/tenant | Concurrency | Purpose |
|---|---|---|---|
| 1: warm-up | 10 | 5 | Baseline floor for all panels |
| 2: normal | 100 | 15 | Typical business day, no contention |
| _EOD repricing_ | — | — | _All curve points updated (market close)_ |
| 3: high | 1000 | 30 | Latency inflection, pool approaching max |
| _Curve correction_ | — | — | _POWER prices fixed post-valuation (re-run scenario)_ |
| 4: stress | 5000 | 50 | Saturation + live market curve churn in background |

Each trade lifecycle exercises all three user roles (FO books, MO
approves/rejects, BO reads invoices) with realistic chaos: 30% amended,
40% delivered, 20% credit-rejected, 5% cancelled mid-flight. All
parameters are combinable (`--ramp --tenants 10 --concurrency 40`).

![Grafana dashboard — staircase load test (18K trades, 3 tenants, 4 phases)](docs/grafana-load-test.png)

Staircase result: throughput saturates at Phase 4 (37 → 13 req/s),
p95 latency inflects to 5–7s. At 50 concurrent clients the connection pool
exhausts intentionally — the test pushes past saturation to confirm
graceful degradation: errors plateau (no cascade), and all metrics return
to baseline within seconds after the burst.

## Observability

All processes emit OpenTelemetry traces and metrics via OTLP
([ADR-0025](docs/adr/0025-observability-stack.md)):

| Signal | Sources |
|---|---|
| Traces | ASP.NET Core, HttpClient, Npgsql, MassTransit |
| Metrics | HTTP request rate/latency/errors, Npgsql connection pool (active/idle/pending), MassTransit consumer duration/receive rate, .NET runtime (GC, heap, working set, thread pool, exceptions, CPU) |
| Health checks | `/health` (aggregate, for load balancers), `/health/detail` (per-check JSON, for dashboards) |

Grafana ships pre-provisioned at `localhost:3000` with a 12-panel
**Seamline Overview** dashboard. All panels respond to the `$service`
dropdown.

## Deploy

```mermaid
graph LR
    SRC["📦 Source code\n+ Dockerfiles"] --> IMG["🐳 Docker images\n(5 services)"]

    IMG --> DC["🐳 <b>docker compose</b>\nlocal dev\n10 containers"]
    IMG --> K3D["☸️ <b>k3d + Helm</b>\nlocal k8s\n11 workloads"]
    IMG --> AWS["🔶 <b>AWS ECS Fargate</b>\nTerraform\nRDS · ALB · ECR"]
    IMG --> AZ["🔷 <b>Azure Container Apps</b>\nBicep\nFlexible Server · ACR"]

    K3D -. "forces" .-> Q["⚙️ probes · migration Job\ngraceful shutdown · PVC"]

    style DC fill:#2496ED,color:#fff
    style K3D fill:#326CE5,color:#fff
    style AWS fill:#FF9900,color:#fff
    style AZ fill:#0078D4,color:#fff
```

Infrastructure is defined three ways — local Kubernetes (Helm), AWS
(Terraform), and Azure (Bicep):

- **`k8s/seamline/`** (Helm): single-node k3d/k3s cluster, 11 workloads
  across two namespaces, full observability pipeline. See [Local Kubernetes](#local-kubernetes-k3s).
- **`infra/aws/`** (Terraform): VPC, RDS PostgreSQL 17.5, ECS Fargate
  (5 services), ALB, ECR, Secrets Manager, GitHub OIDC provider.
- **`infra/azure/`** (Bicep): PostgreSQL Flexible Server, Container Apps,
  ACR, Key Vault, Service Bus, Log Analytics, Entra federated credential.

One GitHub Actions pipeline, OIDC into both clouds, no stored credentials.
Both deploy steps are defined but disabled until infrastructure is
provisioned.

**Migrations** run at startup — each module calls `MigrateAsync()` before
the app accepts traffic. The API and both workers may migrate at the same
time, so one shared PostgreSQL advisory lock (`MigrationLock` in
SharedKernel) serializes every module's migrations. In production, a dedicated
migration job (or init container) would run before the rolling deploy
to avoid the startup penalty and remove `ALTER TABLE` permissions from
the runtime identity.

Multi-stage Dockerfiles keep images lean (`aspnet:10.0`). A full
`docker compose up` starts all ten services locally.

## Local Kubernetes (k3s)

A single-node k3s cluster deploys the entire system via a Helm chart.
Purpose: force every Kubernetes design question (probes, migration ordering,
graceful shutdown, PVC lifecycle) that ECS abstracts away. See
[ADR-0026](docs/adr/0026-local-k3s-deployment.md).

### Prerequisites

- Docker Desktop (builds images; required on macOS and Windows, typical on Linux)
- k3d — runs k3s inside Docker, works on all three platforms:
  - **macOS:** `brew install k3d`
  - **Windows:** `choco install k3d` or `winget install k3d` (run bootstrap in WSL or Git Bash)
  - **Linux:** `curl -s https://raw.githubusercontent.com/k3d-io/k3d/main/install.sh | bash`, or native k3s (`curl -sfL https://get.k3s.io | sh -`) + `export KUBECONFIG=/etc/rancher/k3s/k3s.yaml`
- kubectl, Helm 3

### Quick start

```bash
./k8s/scripts/bootstrap.sh
```

Add to hosts file: `127.0.0.1 seamline.local app.seamline.local grafana.seamline.local jaeger.seamline.local` — the web UI is at http://app.seamline.local
(`/etc/hosts` on macOS/Linux, `C:\Windows\System32\drivers\etc\hosts` on Windows)

**Network exposure.** With k3d, the bootstrap script binds the API server
(random port) and the ingress (80/443) to `127.0.0.1` only, so nothing is
reachable from the LAN. A cluster created before this change keeps its old
bindings — recreate it with `k3d cluster delete seamline` and bootstrap
again. Native k3s listens on all interfaces and cannot simply be bound to
loopback (`--bind-address 127.0.0.1` breaks in-cluster access to the API).
Restrict ports 6443, 80 and 443 with a firewall; note that ServiceLB
forwards 80/443 via DNAT, so a plain `ufw`/`INPUT` rule does not cover
them — filter before NAT (nftables/iptables prerouting) or at the network
edge, or prefer k3d on untrusted networks.

### What it deploys

| Workload | Kind | Namespace |
|---|---|---|
| `seamline-api` | Deployment + Service + Ingress | `seamline` |
| `seamline-valuation-worker` | Deployment | `seamline` |
| `seamline-reporting-worker` | Deployment | `seamline` |
| `seamline-acer-stub` | Deployment + Service | `seamline` |
| `seamline-web` | Deployment + Service + Ingress (`app.seamline.local`) | `seamline` |
| `postgres` | StatefulSet + PVC | `seamline` |
| `rabbitmq` | Deployment | `seamline` |
| `otel-collector` | Deployment + Service | `seamline-observability` |
| `jaeger` | Deployment + Service + Ingress | `seamline-observability` |
| `prometheus` | Deployment + Service | `seamline-observability` |
| `grafana` | Deployment + Service + Ingress | `seamline-observability` |
| `kube-state-metrics` | Deployment + Service | `seamline-observability` |

### Verify

```bash
kubectl get pods -n seamline                          # all Ready
curl http://seamline.local/health                     # 200
open http://jaeger.seamline.local                     # traces
open http://grafana.seamline.local                    # metrics (admin/admin)
```

### Logs

```bash
kubectl logs -f deployment/seamline-api -n seamline
kubectl logs -f deployment/seamline-valuation-worker -n seamline
kubectl logs -f deployment/seamline-reporting-worker -n seamline
```

### Teardown

```bash
./k8s/scripts/teardown.sh
```

### What Kubernetes forced me to change that ECS did not

ECS abstracts away design questions that Kubernetes makes explicit.
Four things changed in application code or deployment topology:

**1. Three probes instead of one health check.**
ECS has a single container health check. Kubernetes splits the question
into liveness (is the process stuck?), readiness (can it serve traffic?),
and startup (is it still initializing?). The non-obvious decision:
readiness deliberately excludes RabbitMQ — pulling the API from Service
endpoints on a broker blip drops *all* HTTP traffic, which is worse than
occasional 500s on the write path. ECS never forced that tradeoff.

**2. Migration ordering became a first-class lifecycle step.**
In docker-compose, `depends_on` lets the API container start and self-migrate
before workers launch. ECS has no equivalent — ordering is implicit.
Kubernetes has no `depends_on` between Deployments either, but makes it explicit:
A `Job` now runs the API image with `--migrate-only` before any
Deployment is applied. Side effect: workers no longer receive migration
credentials at all — a separation of privilege that was always correct
but never enforced until k8s made it unavoidable.

**3. Two shutdown clocks, one previously invisible.**
ECS has a single `stopTimeout`. Kubernetes has `terminationGracePeriodSeconds`
(platform kill deadline) *and* .NET's `HostOptions.ShutdownTimeout` (app
drain window). If they're equal, the platform SIGKILLs before the app
finishes draining. Setting them to 35s/30s is a five-second sentence,
but *knowing* there are two clocks required reading both the kubelet
source and the .NET hosting source. Also surfaced: all Dockerfiles must
use exec-form `ENTRYPOINT ["dotnet", "..."]` so PID 1 is `dotnet`, not
`/bin/sh` — shell-form silently swallows SIGTERM.

**4. Workers gained Kestrel — and the probe semantics diverge from the API.**
Workers were console hosts. Kubernetes probes require HTTP, so workers now
run Kestrel with a single health endpoint and nothing else. The endpoint
was the trivial part. The decision that mattered was what sits behind it:
liveness reflects only in-process state (a wedged consumer, a dead scheduler),
readiness reflects the database alone. Gating liveness on the broker would
turn a broker blip into a cluster-wide restart storm; gating readiness on
the broker would stall rolling updates for no benefit, since no Service
routes to worker pods. That distinction — same probe contract, different
health semantics — is invisible until you deploy a non-API workload into k8s.

Each finding is backed by a concrete diff. See
[ADR-0026](docs/adr/0026-local-k3s-deployment.md) for the full analysis.

### Known limitations

Single node, single replica — no HA, no HPA, no network policies.
No TLS. Observability data is ephemeral. Not in CI.

Images are tagged `:latest` with `imagePullPolicy: Never`, so a re-run of
`bootstrap.sh` would leave the pod spec unchanged; the script ends with an
explicit `kubectl rollout restart` so pods pick up the rebuilt images. If the
ingress stops answering after `k3d cluster stop`/`start` (connection reset
from the load balancer), `kubectl port-forward -n seamline svc/seamline-web
8081:8080` reaches the UI directly.

## Security considerations

This is a demo project with deliberate simplifications — stated here
rather than hidden:

| What | Status | Production upgrade |
|---|---|---|
| JWT signing key | Static in `appsettings.json` | Azure Key Vault / AWS Secrets Manager + rotation |
| Password hashing | PBKDF2-SHA256, 100K iterations | Argon2id (or ASP.NET Identity) |
| Role-based auth | FO/MO/BO via JWT claim, fallback policy requires auth | Fine-grained permissions, RBAC middleware |
| Multi-tenant isolation | EF Core global filter + PostgreSQL RLS | Same — this is production-grade |
| Health detail endpoint | Anonymous, exception text hidden in prod | Behind auth or removed; export to Prometheus instead |
| HTTPS | `UseHttpsRedirection()` in pipeline | TLS termination at ALB/App Gateway |
| Rate limiting | `POST /auth/login` only: 5 per minute per client IP, `X-Forwarded-For` trusted only from configured proxy networks (ADR-0030) | Per-account limit with backoff; edge rate limiting (WAF / API gateway) for all endpoints |
| Audit trail | Append-only, `SELECT`/`INSERT` grants only | Same — this is production-grade |
| Index fixings | Middle office only, append-only, publisher recorded; any weekday is accepted, a future one included, because the demo trades future months and has no market clock | Reject a fixing dated after the market's today; four-eyes on manual publication; versioned corrections (ADR-0035 revisit criteria) |
| Stored credentials | None — OIDC workload identity federation | Same |

## Status

| Phase | Focus | Highlights |
|---|---|---|
| 1 — skeleton | Module boundaries, domain, multi-tenancy | 7 arch-test rules in CI; credit-limit saga ([ADR-0008](docs/adr/0008-saga-placement-and-ownership.md)); full trade lifecycle ([ADR-0011](docs/adr/0011-trade-lifecycle-extension.md)); EF Core filter + PostgreSQL RLS ([ADR-0005](docs/adr/0005-multi-tenancy.md)); JWT FO/MO/BO roles ([ADR-0013](docs/adr/0013-identity-custom-jwt-auth.md)) |
| 2 — async | Workers, real market data, RabbitMQ | `Valuation.Worker` EOD MtM ([ADR-0014](docs/adr/0014-valuation-worker.md)); `Reporting.Worker` REMIT ([ADR-0015](docs/adr/0015-reporting-worker.md)); stress scenarios ([ADR-0016](docs/adr/0016-stress-scenarios.md)); RabbitMQ transport ([ADR-0017](docs/adr/0017-rabbitmq-transport.md)); ENTSO-E/EIA curve import ([ADR-0018](docs/adr/0018-curve-import.md)); MtM-based credit exposure |
| 3 — deploy (AWS) | Docker, Terraform, CI/CD | Multi-stage Dockerfiles, `docker-compose.yml`; Terraform VPC/RDS/ECS/ALB/ECR; GitHub Actions OIDC → ECR push |
| 4 — docs & polish | Architecture diagram, ADR consistency | Mermaid diagram, README structure, ADR style pass |
| 5 — Azure | Cloud portability lane | Bicep infra ([ADR-0023](docs/adr/0023-container-apps-and-bicep.md)); Azure Service Bus transport ([ADR-0020](docs/adr/0020-azure-service-bus-transport.md)); Azure Functions Timer trigger ([ADR-0022](docs/adr/0022-serverless-valuation-trigger.md)); portability arch-test ([ADR-0021](docs/adr/0021-portability-enforced-in-ci.md)); one pipeline, both clouds ([ADR-0024](docs/adr/0024-github-actions-federation.md)) |
| 6 — web UI | Making the backend visible | React + Mantine SPA behind a same-origin nginx proxy; OpenAPI as a committed, CI-checked contract; real approver recorded through the saga; 409 for invalid transitions; per-IP login limiting; second demo tenant; Playwright E2E ([ADR-0030](docs/adr/0030-web-ui.md)). Risk/audit read models: EOD run id, live MtM with server totals, exposure shared with the credit check, credit reservations released on delivery and moved on amend, full lifecycle audit, Hangfire dashboard in Development ([ADR-0031](docs/adr/0031-risk-read-models-for-the-ui.md)) |
| 7 — CTRM | Physical commodity processes | Commodity master data with units ([ADR-0033](docs/adr/0033-commodity-master-data.md)); coal cargoes: nomination, B/L within tolerance as delivery, quality-adjusted provisional and final invoices ([ADR-0034](docs/adr/0034-coal-cargo-logistics.md), [ADR-0037](docs/adr/0037-shipment-lives-in-trading.md)); formula pricing with append-only index fixings and per-trade valuation of the fixed share ([ADR-0035](docs/adr/0035-formula-pricing.md), [ADR-0038](docs/adr/0038-price-fixing-is-confirmed-in-trading.md)); gas storage with a movement ledger and stock at WACOG valued in the EOD run ([ADR-0036](docs/adr/0036-gas-storage-inventory.md), [ADR-0040](docs/adr/0040-inventory-publishes-no-events.md)). Scope and order: [ADR-0032](docs/adr/0032-ctrm-scope.md) |
| — k8s | Local Kubernetes | Helm chart, k3d bootstrap, health probes (liveness/readiness/startup), migration Job, graceful shutdown, OTel Collector → Jaeger pipeline ([ADR-0026](docs/adr/0026-local-k3s-deployment.md)) |

The code delta between AWS and Azure is one thing: the MassTransit transport
branch (`InMemory` | `RabbitMq` | `AzureServiceBus`). Everything else —
secrets, compute, database, telemetry — is platform-abstracted or identical,
enforced by an architecture test that fails the build if any `AWSSDK.*` or
`Azure.*` package leaks into a module assembly ([ADR-0021](docs/adr/0021-portability-enforced-in-ci.md)).

<details><summary>ADRs (40 decisions)</summary>

| ADR | Topic |
|---|---|
| [0001](docs/adr/0001-modular-monolith.md) | Modular monolith instead of microservices |
| [0002](docs/adr/0002-service-extraction-criteria.md) | Extracting a process without extracting a database |
| [0003](docs/adr/0003-hangfire-vs-masstransit-scheduling.md) | Hangfire vs MassTransit `Schedule<>`: instance timeout vs recurring work |
| [0004](docs/adr/0004-transactional-outbox.md) | Transactional outbox for published events (amended by 0042) |
| [0005](docs/adr/0005-multi-tenancy.md) | Multi-tenancy: shared schema + `tenant_id`, not database-per-tenant |
| [0006](docs/adr/0006-audit-trail-instead-of-event-sourcing.md) | Versioned append-only history instead of Event Sourcing |
| [0007](docs/adr/0007-decimal-rounding.md) | `decimal` for money and volume, explicit rounding |
| [0008](docs/adr/0008-saga-placement-and-ownership.md) | Credit-limit saga: lives in Trading, only engages on a limit breach |
| [0009](docs/adr/0009-masstransit-version-pin.md) | MassTransit pinned to 8.5.10 — 9.x requires a commercial license |
| [0010](docs/adr/0010-audit-module-placement.md) | Audit module placement: a pure sink, never publishes |
| [0011](docs/adr/0011-trade-lifecycle-extension.md) | Trade lifecycle: `Cancelled`/`Amended`/`Delivered` |
| [0012](docs/adr/0012-marketdata-settlement-first-entities.md) | MarketData and Settlement's first entities |
| [0013](docs/adr/0013-identity-custom-jwt-auth.md) | Identity: custom JWT auth, Front/Middle/Back Office roles |
| [0014](docs/adr/0014-valuation-worker.md) | Valuation.Worker: real mark-to-market |
| [0015](docs/adr/0015-reporting-worker.md) | Reporting.Worker: simplified REMIT submission |
| [0016](docs/adr/0016-stress-scenarios.md) | Stress scenarios instead of VaR: flat and single-commodity shocks |
| [0017](docs/adr/0017-rabbitmq-transport.md) | RabbitMQ transport, config-driven; in-memory transport for tests |
| [0018](docs/adr/0018-curve-import.md) | Curve import: real free day-ahead sources (ENTSO-E, EIA), synthetic default |
| [0019](docs/adr/0019-cloud-portability-strategy.md) | Cloud portability: differences live in IaC and config, never in code |
| [0020](docs/adr/0020-azure-service-bus-transport.md) | Azure Service Bus as a config-selected MassTransit transport |
| [0021](docs/adr/0021-portability-enforced-in-ci.md) | Portability enforced in CI: no cloud SDK in module assemblies |
| [0022](docs/adr/0022-serverless-valuation-trigger.md) | Serverless trigger: Azure Function Timer as an alternative to Hangfire |
| [0023](docs/adr/0023-container-apps-and-bicep.md) | Container Apps (not AKS) and Bicep alongside Terraform |
| [0024](docs/adr/0024-github-actions-federation.md) | GitHub Actions with workload identity federation, not Azure DevOps |
| [0025](docs/adr/0025-observability-stack.md) | Observability: vanilla OTel SDK + OTLP, ADOT sidecar on AWS, App Insights on Azure |
| [0026](docs/adr/0026-local-k3s-deployment.md) | Local k3s deployment: Helm chart, probes, migration Job, graceful shutdown |
| [0027](docs/adr/0027-credit-reservation-concurrency.md) | Credit reservation concurrency: `pg_advisory_xact_lock` per counterparty |
| [0028](docs/adr/0028-testing-strategy.md) | Testing strategy: what each layer proves and what it deliberately skips |
| [0029](docs/adr/0029-init-process-pid1.md) | tini as PID 1: unhandled exceptions terminate the container instead of hanging |
| [0030](docs/adr/0030-web-ui.md) | Thin web UI: React, same-origin `/api` proxy, OpenAPI as the committed contract |
| [0031](docs/adr/0031-risk-read-models-for-the-ui.md) | Risk & audit read models: EOD run id, one exposure calculation, reservations that follow the trade (amended by 0041, extended by 0043) |
| [0032](docs/adr/0032-ctrm-scope.md) | Scope: from an ETRM core to a CTRM — what is missing, in which order it is built *(implemented)* |
| [0033](docs/adr/0033-commodity-master-data.md) | Commodity master data and units of measure |
| [0034](docs/adr/0034-coal-cargo-logistics.md) | Coal cargo: actualization within a tolerance, quality-adjusted provisional and final invoices (amended by 0037) |
| [0035](docs/adr/0035-formula-pricing.md) | Formula pricing and append-only daily index fixings (amended by 0038) |
| [0036](docs/adr/0036-gas-storage-inventory.md) | Gas storage: Inventory module and WACOG (amended by 0040) |
| [0037](docs/adr/0037-shipment-lives-in-trading.md) | The shipment lives in Trading: one outbox, loading and delivery in one transaction (amends 0034) |
| [0038](docs/adr/0038-price-fixing-is-confirmed-in-trading.md) | Back office confirms the final price in Trading; no fixing event from MarketData (amends 0035) |
| [0039](docs/adr/0039-integration-tests-wait-for-consumers.md) | Integration tests wait for the consumer they depend on, not for a clock; the test host starts after the bus |
| [0040](docs/adr/0040-inventory-publishes-no-events.md) | Inventory publishes no events (its ledger is the audit record) and keeps WACOG at 12 dp (amends 0036) |
| [0041](docs/adr/0041-eod-run-marker-per-tenant.md) | The latest EOD run is a per-tenant run marker, so a run that valued nothing is not hidden behind an older one (amends 0031) |
| [0042](docs/adr/0042-consumer-outbox-for-trading-endpoints.md) | Trading's consumers and saga publish through the consumer outbox, so an event leaves only with its committed write (amends 0004) |
| [0043](docs/adr/0043-reservation-follows-the-approval-decision.md) | The credit reservation follows the approval decision through events in Risk; only the credit check stays synchronous (extends 0031) |

</details>
