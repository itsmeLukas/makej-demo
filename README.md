# MAKEJ — Backend portfolio

A C#/.NET job and task management API for small trade and field-service teams. This repository is a selected, runnable backend snapshot of an independently developed product, maintained as a developer portfolio.

[![Backend CI](https://github.com/itsmeLukas/makej-demo/actions/workflows/backend-ci.yml/badge.svg?branch=main)](https://github.com/itsmeLukas/makej-demo/actions/workflows/backend-ci.yml)

**Status:** local technical preview, not a production-ready application. The snapshot contains the backend foundation; authentication, tenant isolation, UI and voice AI are not included. Use synthetic data only and bind the API to loopback.

## Engineering highlights

| Area | Implementation |
| --- | --- |
| API | ASP.NET Core 10 Minimal APIs, feature-oriented vertical slices, typed results, request DTO validation |
| Persistence | EF Core, PostgreSQL 17, migrations, async queries, read-only projections |
| Domain | Encapsulated job and task entities, explicit update methods and task state transition |
| Reliability | ProblemDetails, correlated error logging, automatic entity timestamps via SaveChangesInterceptor |
| Testing | xUnit, WebApplicationFactory, real PostgreSQL integration tests with Testcontainers |
| CI | GitHub Actions, NuGet vulnerability audit, release build and automated tests |

The [initial snapshot's main CI run](https://github.com/itsmeLukas/makej-demo/actions/runs/49113447868) passed 94 tests with zero build warnings or errors (commit `6d686ab`, 13 December 2026). The badge reports the current main workflow, not an assurance of production security.

## Explore the code

- [Architecture overview](docs/architecture.md) — request flow, code organization and trade-offs.
- [Architecture decisions](docs/decisions/README.md) — vertical slices, real database tests and auditing.
- [API examples](demo.http) — create a job, add a task, update and complete it.
- [Roadmap](docs/roadmap.md) — current capabilities and planned product work.

## Run the tests

Install the .NET 10 SDK and start a Docker engine. From the repository root:

```sh
dotnet test Makej.slnx --configuration Release
```

Testcontainers starts isolated PostgreSQL containers; the Compose database is not required for these tests.

## Run the API locally

The following commands assume a POSIX shell and a trusted local checkout. Create .env from .env.example only if it does not already exist. Replace the example password with your own local value; never commit .env or a connection string.

```sh
test -e .env || cp .env.example .env
# Edit .env before continuing.
docker compose up -d --wait
dotnet tool restore --tool-manifest dotnet-tools.json
dotnet restore Makej.slnx
```

Set the connection string in the demo project's User Secrets, replacing the placeholder with your local password. If the password contains connection-string delimiters, use proper Npgsql connection-string quoting.

```sh
dotnet user-secrets set "ConnectionStrings:PostgresConnection" \
  "Host=127.0.0.1;Port=5434;Database=makej_demo;Username=makej_demo;Password=REPLACE_WITH_LOCAL_PASSWORD" \
  --project backend/src/Makej.Api
ASPNETCORE_ENVIRONMENT=Development dotnet ef database update --project backend/src/Makej.Api
ASPNETCORE_ENVIRONMENT=Development dotnet run --project backend/src/Makej.Api --no-launch-profile -- --urls http://127.0.0.1:5162
```

The HTTP-only local launch may log an HTTPS redirection warning when no HTTPS port is configured. This setup is intentionally restricted to loopback.

From another terminal:

```sh
curl --fail http://127.0.0.1:5162/api/health
```

Development OpenAPI is available at [http://127.0.0.1:5162/openapi/v1.json](http://127.0.0.1:5162/openapi/v1.json). Follow [demo.http](demo.http) to exercise the API using generated IDs. Stop the API with Ctrl+C and run `docker compose down` to stop the database while retaining its volume. Do not remove the volume unless intentionally deleting local demo data.

The automated tests and build are verified in CI. On 14 December 2026, an isolated quick-start check of the backend snapshot also passed, including Docker Compose, database migrations, API startup and all ten API examples.

## Author and AI-assisted development

Developed by Lukáš Halouzka. AI-assisted development is used for architecture discussions, code reviews, testing, automation and documentation.

## Licensing and availability

Copyright © 2026 Lukáš Halouzka. All rights reserved.

This repository is provided for portfolio demonstration and technical evaluation. You may clone, build, run, test and locally modify the code solely for evaluation purposes.

Commercial use, production deployment and redistribution outside the permissions granted by GitHub's Terms of Service or applicable law require prior written permission.

This project is not open source. Third-party dependencies remain subject to their respective licenses.
