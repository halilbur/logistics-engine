# Logistics Engine — Roadmap

A living backlog of what to build and try next. This is intentionally broader than the
current design spec: the spec ([`specs/2026-06-10-logistics-engine-design.md`](superpowers/specs/2026-06-10-logistics-engine-design.md))
is a point-in-time design for **M1**, while this file tracks everything beyond it.

Goal of the project: a small but credible distributed-systems reference — built to **learn
how these patterns are actually done** and to demonstrate that competence. Bias: keep each
step finishable and meaningful; avoid over-engineering.

---

## Now — M1 (committed)

Working event-driven core:

- Phase 0 — foundation: runnable API, wired Shipping worker, transactional outbox.
- Phase 1 — 2-step Order→Shipment flow: Kafka, outbox dispatchers, idempotent consumers,
  choreographed saga with compensation, retry + DLQ, symmetric outbox.
- CI pipeline (GitHub Actions): build + unit + Testcontainers integration on every push.
- Health checks (`/health/live`, `/health/ready`) probing Postgres + Kafka.
- Light observability: OpenTelemetry metrics → Prometheus → one Grafana dashboard.
- Tests: domain unit tests + four Testcontainers integration scenarios.

**M1 is a complete, defensible project on its own.** Finish it, then reassess what's below.

---

## Next — reassess after M1

### M2 — Senior polish
Small, independent additions that make the core read as professional, mature work:

- Correlation IDs + structured logging (one id: HTTP → outbox row → Kafka header → consumer logs).
- Graceful shutdown for dispatchers/consumers (drain in-flight work on SIGTERM).
- ADRs — promote the design decisions into `docs/adr/` records.
- Input validation + richer RFC-7807 ProblemDetails on the API.
- `GetOrderDetails` read/query endpoint (read/write separation, CQRS-lite).
- Built-in ASP.NET Core rate limiting on the API.

### M3 — Deepen the saga
- Add `Logistics.Modules.Payment` + `Logistics.Worker.Payment`; refactor the flow to
  **Order → Payment → Shipment** with cascading compensation (refund the payment **and**
  cancel the order when shipment fails).
- This is a deliberate refactor (changes Shipping's trigger from `OrderCreated` to
  `PaymentSucceeded`), not a bolt-on.
- **Re-opens the saga-style decision:** choreography vs orchestration — orchestration likely
  wins once the flow is 3 steps with cascading compensation.

---

## Later — infrastructure showcase

- Kubernetes (kind/minikube): manifests or a Helm chart, resource limits, liveness/readiness probes.
- Terraform / Azure IaC: resource group + AKS + Azure Database for PostgreSQL (`plan`-only is acceptable).
- Distributed tracing (Jaeger or Tempo), traces correlated by the correlation id.
- Elasticsearch for order/product search.

---

## Experiments & alternative implementations (compare approaches)

The point of these is to learn a concept *twice* — once by hand, once with the
production-grade tool — so the trade-off can be explained, not just named.

- **MassTransit:** reimplement the messaging layer (consumers, retry, DLQ, outbox, saga)
  with MassTransit and compare against the raw `Confluent.Kafka` build — what the framework
  hides, what hand-rolling teaches, and when you'd actually pick which.
- **Schema Registry + Avro/Protobuf** vs the hand-rolled JSON contracts in `Logistics.Contracts`
  — event evolution and compatibility.
- **Orchestration saga** vs the choreography version (once the flow is 3-step in M3).
- **Redis caching** on a read-heavy query path (e.g. `GetOrderDetails`) — cache-aside, invalidation.
- **Auth:** JWT bearer / OAuth on the API; per-endpoint authorization.

---

## Parking lot

Ideas to revisit; not yet sized or committed.

- _(add as they come up)_
