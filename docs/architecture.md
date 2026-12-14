# Architecture overview

MAKEJ's current snapshot is a single ASP.NET Core API backed by PostgreSQL. Jobs represent work orders and tasks represent individual activities within a job. This is a deliberately small backend, not a distributed system.

## Request flow

```mermaid
flowchart LR
    Client["Local HTTP client"] --> API["ASP.NET Core Minimal API"]
    API --> Slice["Feature endpoint + request DTO"]
    Slice --> Model["Domain methods (writes)"]
    Slice --> Read["DTO projection (reads)"]
    Model --> EF["EF Core DbContext"]
    Read --> EF
    EF --> DB[("PostgreSQL")]
    EF -. "SaveChanges" .-> Audit["Timestamp interceptor"]
    API -. "Exceptions" .-> Errors["ProblemDetails + safe logging"]
```

## Repository guide

| Path | Responsibility |
| --- | --- |
| `backend/src/Makej.Api/Features/` | Job and task use cases, request/response contracts and HTTP mapping |
| `backend/src/Makej.Api/Models/` | Domain state, invariants and explicit mutation methods |
| `backend/src/Makej.Api/Data/` | EF Core mapping, migrations and audit interceptor |
| `backend/src/Makej.Api/Shared/` | Common interfaces and global exception handling |
| `backend/tests/Makej.Api.Tests/` | Domain, persistence, HTTP endpoint and migration tests |

Writes use EF Core tracked entities and SaveChangesAsync; list/detail endpoints use AsNoTracking and DTO projection. Job details include tasks. Task updates and completion look up both job and task IDs. Job-to-task relationships use an explicit foreign key and restricted deletion.

## Current HTTP surface

| Method | Route | Success |
| --- | --- | --- |
| GET | /api/health | 200 |
| GET | /api/jobs | 200 |
| GET | /api/jobs/{id} | 200 |
| POST | /api/jobs | 201 |
| PUT | /api/jobs/{jobId} | 204 |
| POST | /api/jobs/{jobId}/tasks | 201 |
| PUT | /api/jobs/{jobId}/tasks/{taskId} | 204 |
| PUT | /api/jobs/{jobId}/tasks/{taskId}/complete | 204 |

Request validation and missing-resource responses are covered by tests. Task completion is idempotent for a completed task. Attempting to complete a cancelled task returns 409 Conflict; cancellation is not exposed by this snapshot's API. The health endpoint is a basic process response, not a database readiness probe.

## Deliberate limitations

This snapshot does not contain authentication or tenant isolation, public deployment, a frontend, pagination, a full security audit, or AI. It is local-only. There is no generic repository layer: the endpoints depend directly on EF Core. This reduces ceremony for a small application but would require reconsideration as use cases and cross-cutting needs grow.

See [decisions](decisions/README.md) for the reasoning and [roadmap](roadmap.md) for future product scope.
