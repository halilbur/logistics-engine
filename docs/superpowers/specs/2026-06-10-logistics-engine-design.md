# Logistics Engine — Event-Driven Refactor: Design Spec

- **Date:** 2026-06-10
- **Status:** Draft — awaiting author review before plan
- **Committed scope:** M1 — Working event-driven core (M2/M3 and beyond live in [`../../ROADMAP.md`](../../ROADMAP.md))
- **Author:** halilbur (with Claude Code)
- **Project type:** Learning / portfolio reference project (NOT a business product — bias toward simple, deep-but-narrow)

## 1. Goal & Narrative

Turn the current .NET 8 modular-monolith skeleton into a small but credible distributed-systems reference project. The story it must tell:

> *An event-driven system where Ordering and Shipping are independently deployed, communicate only over Kafka, and survive failure — via a transactional outbox, an idempotent consumer, a choreographed saga with compensation, and a dead-letter queue — all observable on a Grafana dashboard.*

The point is to **prove understanding of the patterns**, not to ship a product. Every pattern is hand-built (raw client) so it can be explained.

## 2. Scope

Sequenced into milestones so the project is **finished and demoable early**. Only **M1 is
committed**; everything beyond it lives in [`../../ROADMAP.md`](../../ROADMAP.md) and is
reassessed once M1 runs.

### Committed: M1 — Working event-driven core
- Phase 0 — finish the foundation (runnable API, wired Shipping worker, transactional outbox).
- Phase 1 — 2-step event-driven order→shipment flow: Kafka, outbox dispatchers, idempotent consumers, choreographed saga with compensation, retry + DLQ, symmetric outbox.
- **CI pipeline** (GitHub Actions) — build + unit + Testcontainers integration on every push/PR (§8).
- **Health checks** — `/health/live`, `/health/ready` per host, probing Postgres + Kafka (§4, §7).
- Light observability — OpenTelemetry metrics → Prometheus → one Grafana dashboard.
- Tests — domain unit tests + four Testcontainers integration scenarios.
- Build harness — shared-state ledger + headless-CLI orchestration workflow (see §10).

**M1 is a complete, defensible project on its own.** When it runs end-to-end with green tests
and a README, you can stop there or continue along the roadmap.

**Beyond M1 (see [`../../ROADMAP.md`](../../ROADMAP.md)):** M2 senior polish (correlation IDs,
graceful shutdown, ADRs, validation, query endpoint, rate limiting), M3 Payment 3-step saga,
then the infrastructure showcase (k8s, Terraform, tracing, Elasticsearch) and experiments
(e.g. reimplementing the messaging with MassTransit).

## 3. Locked decisions

| # | Decision | Choice | Rationale |
|---|----------|--------|-----------|
| 1 | Multi-agent orchestration role | **Dev workflow only** | Keeps this one project; lean on existing tooling instead of building a router. |
| 2 | Project scope | **Tight spine, deep** | Strong proof-per-effort; depth beats breadth for a portfolio piece. |
| 3 | Saga style | **Choreography** (M1) | Valid for M1's 2-step flow; fewest moving parts. Re-opens at M3 (Payment) — orchestration likely better for 3 steps. |
| 4 | Deployment topology | **Split worker** (API + Shipping.Worker) | Honest distributed boundary; integration tests cross a real process boundary. |
| 5 | Kafka integration | **Raw Confluent.Kafka** | Hand-build outbox/idempotency/DLQ — the code is the proof of understanding. |
| 6 | Event contracts placement | **Dedicated `Logistics.Contracts`** | Keeps the cross-service wire format separate from generic abstractions. |
| 7 | Testing depth | **4 integration scenarios + unit** | The four scenarios are the headline proof; matches the brief's acceptance bar. |
| 8 | Result-event publishing | **Symmetric outbox on both sides** | No dual-write; reuses the same pattern on Shipping that Ordering already uses. |

## 4. Target architecture

### Topology (`docker compose up`)

```
        ┌─────────────┐                 ┌──────────────┐
        │  postgres    │                 │    kafka      │  (KRaft, single broker)
        └─────────────┘                 └──────────────┘
           ▲   ▲                            ▲        ▲
   ordering│   │shipping            orders. │        │ shipments.
    schema │   │ schema              events │        │  events
        ┌──┴───────────┐   publish      ┌───┴─────────────────┐
        │  Logistics.Api │ ────────────▶ │ Logistics.Worker.    │
        │  (Ordering)    │ ◀──────────── │   Shipping (Shipping) │
        └───────────────┘   consume      └─────────────────────┘
```

- **`Logistics.Api`** (HTTP + background services): `PlaceOrder` endpoint; **Ordering outbox dispatcher** (publishes `orders.events`); **shipments consumer** (consumes `shipments.events` → updates Order status). Owns `OrderingDbContext` (`ordering` schema).
- **`Logistics.Worker.Shipping`** (background services only): **orders consumer** (consumes `orders.events` → creates Shipment); **Shipping outbox dispatcher** (publishes `shipments.events`). Owns `ShippingDbContext` (`shipping` schema).
- Both hosts expose **`/health/live`** and **`/health/ready`** endpoints (probe Postgres + Kafka).
- The two hosts share **nothing** but Kafka topics and the Postgres server (separate schemas). Symmetric: each host has one consumer + one outbox dispatcher.

### Solution layout (new pieces in **bold**)

```
src/
  Logistics.Api                      (existing) Ordering HTTP + dispatcher + shipments consumer
  Logistics.Modules.Ordering         (existing) + OutboxMessages, ProcessedMessages, event handling
  Logistics.Modules.Shipping         (existing) + OutboxMessages, ProcessedMessages, consumer logic
  Logistics.Shared                   (existing) generic abstractions + shared outbox/inbox base
  **Logistics.Contracts**            event records: OrderCreated, ShipmentCreated, ShipmentFailed
  **Logistics.Worker.Shipping**      new host: orders consumer + shipping dispatcher
tests/
  **Logistics.UnitTests**            domain rules
  **Logistics.IntegrationTests**     Testcontainers (Postgres + Kafka)
```

## 5. Phase 0 — Foundation (no Kafka yet)

Fixes the gaps the brief assumed away (there is no outbox, no `app.Run()`, Shipping is unwired).

- Add `app.Run()` to `Program.cs` (API currently never serves requests).
- Fix `ShippingDbContext`: the `DbSet<Shipment>` is misnamed `Orders` → rename to `Shipments`.
- Add **transactional outbox** `ordering.OutboxMessages` (`Id`, `Type`, `Payload` jsonb, `OccurredAt`, `ProcessedAt` nullable). In `PlaceOrderHandler`, write the `OrderCreated` outbox row **in the same `SaveChanges` transaction** as the `Order`.
- Create `Logistics.Worker.Shipping` host; add Shipping's EF migration for the `shipping` schema.
- Create `Logistics.Contracts` with the three event records (each carries an `EventId : Guid` — the dedup key).

**Deliverable / acceptance:** `docker compose up postgres` + run API → `POST /api/orders` writes the order **and** an `OrderCreated` outbox row atomically; verified by a test. Nothing publishes yet.

## 6. Phase 1 — Event-driven flow

### Topics
- `orders.events` — produced by API (`OrderCreated`).
- `shipments.events` — produced by Worker (`ShipmentCreated`, `ShipmentFailed`).
- `shipping.orders.events.dlq` — Worker's DLQ for poison `orders.events` messages.
- `ordering.shipments.events.dlq` — API's DLQ for poison `shipments.events` messages.

Messages are keyed by `EventId`; at-least-once delivery → consumers must be idempotent.

### Components
- **Outbox dispatcher** (`BackgroundService`, one per host): polls `OutboxMessages WHERE ProcessedAt IS NULL`, publishes to the host's topic, marks `ProcessedAt`.
- **Idempotent consumer** (`BackgroundService`, one per host): on each message, check `ProcessedMessages` (inbox table, PK = `EventId`); skip if seen, else process + record `EventId` **in the same transaction** as the business change.
- **Shipping side:** consume `OrderCreated` → create `Shipment` → write `ShipmentCreated` (or `ShipmentFailed`) to `shipping.OutboxMessages` in the same transaction.
- **Ordering side (saga reaction):** consume `ShipmentCreated` → `Order.Status = Shipped`; consume `ShipmentFailed` → `Order.Status = Canceled` (**compensation**).

### Data flow

```
Happy:    POST /orders → Order+Outbox(OrderCreated) ──dispatch──▶ orders.events
          ──▶ Worker: create Shipment + Outbox(ShipmentCreated) ──dispatch──▶ shipments.events
          ──▶ API: Order.Status = Shipped

Failure:  Worker can't fulfil (e.g. no carrier) → Shipment + Outbox(ShipmentFailed)
          ──▶ shipments.events ──▶ API: Order.Status = Canceled  (compensation)
```

### Error handling — two distinct paths

- **Business failure** = `ShipmentFailed`, a *normal domain event* that drives compensation. Never a DLQ case.
- **Technical failure** = exceptions / poison messages. Consumer retries N times with backoff; on terminal failure, produce the message to the consumer's DLQ topic with failure metadata, then commit the offset so the partition is not blocked.

### Acceptance criteria
- Local order creation produces a Shipment via Kafka.
- The same `OrderCreated` delivered twice yields exactly one Shipment.
- A forced fulfilment failure drives the Order to `Canceled` via `ShipmentFailed`.
- A poison message lands in the DLQ and the offset advances.
- Integration tests (Postgres + Kafka) are green.

## 7. Observability (light)

- OpenTelemetry **metrics** from both hosts → Prometheus → **one** Grafana dashboard.
- Metrics: orders placed, **outbox lag** (age/count of oldest unprocessed row), shipments created, consumer errors, **DLQ depth**, (optional) end-to-end latency histogram.
- `compose.yaml` gains `prometheus` + `grafana`.
- **Acceptance:** at least one working Grafana dashboard; README screenshot + "how to open it." Tracing is future work.

## 8. Testing strategy

- **Unit:** `Order.AddItem` guards, Shipment creation rules, inbox dedup logic.
- **Integration (Testcontainers: Postgres + Kafka), four headline scenarios:**
  1. Happy path: order → shipment end to end.
  2. Idempotency: duplicate `OrderCreated` → exactly one Shipment.
  3. Compensation: forced `ShipmentFailed` → Order `Canceled`.
  4. DLQ: poison message → lands in DLQ, offset advances.

### Continuous integration (GitHub Actions)
- `.github/workflows/ci.yml` runs on every push / PR: restore → build → unit tests →
  Testcontainers integration tests (Docker is available on GitHub-hosted runners).
- Acceptance: the workflow is green on `main`; a red build blocks merge.

## 9. Constraints (from the brief)

- Do **not** break the existing Ordering place-order flow.
- Everything runs locally via `docker compose up`; secrets / connection strings come from env.
- "Done" for a feature = works + tests pass + README documents how to run it.
- No half-finished or fake structures; no invented libraries.

## 10. Build harness (development workflow)

The multi-agent orchestration is **dev workflow only** — no router is built. It is a shared-state ledger plus thin headless-CLI invocation.

### Shared memory = externalized state in the repo
Separate headless CLI sessions are separate processes with no shared RAM, so coordination state lives in files under `docs/orchestration/`:
- `PROTOCOL.md` — the rules every model follows: read state → do your phase → update state → append a run log.
- `STATE.md` — the live board (`todo`/`doing`/`done` per phase, owner = model/phase, handoff notes for the next model).
- `runs/<timestamp>-<phase>.md` — append-only per-run logs (one file per run → no clobber on parallel/critique runs).

Cross-CLI: Claude Code auto-loads `CLAUDE.md`, Codex auto-loads `AGENTS.md`. Both are one-line pointers to `PROTOCOL.md` so every model loads the same rules with no per-call prompting.

### Phase → tool → model mapping

| Phase | Tool | Model (indicative) |
|-------|------|--------------------|
| Warm-up / review context | exploration + `/code-review` | "high" tier |
| Plan prep | `superpowers:writing-plans` | strong (Opus 4.8 / GPT high) |
| Plan critique → revise | `ask` skill (fans out to GPT/Gemini/Grok/etc.) + `advisor` | Fable 5 to find flaws |
| Implement | `superpowers:executing-plans` | Sonnet 4.6 |
| Final review | `superpowers:requesting-code-review` / `/code-review` | "high" tier |

### Invocation (headless)

```powershell
# Plan phase on Claude (Opus)
claude -p "Follow PROTOCOL.md. You are phase P2. Write the impl plan." `
  --model claude-opus-4-8 --permission-mode acceptEdits --output-format stream-json

# Implement phase on Codex (GPT)
codex exec "Follow PROTOCOL.md. You are phase P4. Execute plans/phase1.md." `
  -m gpt-5.x --cd . --sandbox workspace-write
```

> CLI flags evolve — confirm with `claude --help` / `codex --help` before scripting.

### Orchestrator
- `scripts/orchestrate.ps1`: one function per phase, run **sequentially** (the pipeline is sequential by nature).
- Between phases, the human reviews `STATE.md` — that checkpoint is intentional.
- Use the `ask` skill for the multi-model critique fan-out instead of hand-rolling N headless calls.
- Commit `STATE.md` after each phase so every handoff is a diff.

These harness files (`PROTOCOL.md`, `STATE.md`, `scripts/orchestrate.ps1`, `CLAUDE.md`/`AGENTS.md` pointers) are scaffolded during implementation, not before plan approval.

## 11. Roadmap & future work

Everything beyond M1 is tracked in **[`../../ROADMAP.md`](../../ROADMAP.md)** — the single
source of truth for M2 (senior polish), M3 (Payment 3-step saga), the infrastructure
showcase (Kubernetes, Terraform, distributed tracing, Elasticsearch), and experiments
(MassTransit, Schema Registry, orchestration saga, Redis, auth).

## 12. Risks

- Raw Kafka means more hand-written plumbing — mitigated by keeping the topic/flow surface tiny (one event each way).
- Symmetric outbox doubles the dispatcher code — mitigated by extracting a shared outbox/inbox base in `Logistics.Shared`.
- Testcontainers + Kafka can be slow/flaky in CI — keep the integration set to the four headline scenarios.
