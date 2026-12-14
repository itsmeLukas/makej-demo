# 001 — Feature-oriented vertical slices

**Status:** implemented in this snapshot.

**Context:** The API consists of small job and task use cases. A traditional controller/service/repository split would spread each simple operation across several files and abstractions.

**Decision:** Organize Minimal API mappings and request/response contracts by feature. Inject the EF Core context directly into endpoints, put entity invariants and state transitions in domain methods, and centralize shared error handling.

**Trade-offs:** Related use-case code stays close together, and there is less indirection. Endpoints are coupled to persistence; more complex orchestration, duplicate behavior or transaction boundaries may justify extracting services later. Avoid adding abstractions without a demonstrated need.

**Evidence:** The create, read, update and complete feature folders, Job and JobTask models, and endpoint integration tests.
