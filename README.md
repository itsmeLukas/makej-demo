# MAKEJ — Backend portfolio preview

A local-only technical preview of a job and task management API, prepared for developer portfolio evaluation. This initial snapshot is a backend foundation, not a released product.

## Included

- ASP.NET Core 10 Minimal APIs organized by vertical slices.
- EF Core and PostgreSQL, explicit domain methods and migrations.
- Job creation, listing, details and updates; task creation, updates and completion.
- Validation, structured logging, ProblemDetails and entity auditing.
- xUnit and PostgreSQL integration tests using Testcontainers.

Authentication, tenant isolation, a frontend and AI features are not included in this initial snapshot. Do not expose the API to a network, deploy it publicly or use real data.

## Local verification

Requires the .NET 10 SDK and a running Docker engine. From the repository root:

    dotnet test Makej.slnx --configuration Release

The integration tests start their own PostgreSQL containers; the Compose database is not needed for them.

## Local API

On a POSIX shell, copy .env.example to .env only if .env does not already exist. Set your own local database password, then:

    docker compose up -d --wait
    dotnet tool restore --tool-manifest dotnet-tools.json

Configure ConnectionStrings:PostgresConnection in the demo project's User Secrets, using host 127.0.0.1, port 5434, database makej_demo, user makej_demo, and the password from your local .env. Do not commit the password or connection string. Example command (replace the placeholder locally):

    dotnet user-secrets set "ConnectionStrings:PostgresConnection" "Host=127.0.0.1;Port=5434;Database=makej_demo;Username=makej_demo;Password=REPLACE_WITH_LOCAL_PASSWORD" --project backend/src/Makej.Api

Apply migrations and run on loopback only:

    ASPNETCORE_ENVIRONMENT=Development dotnet ef database update --project backend/src/Makej.Api
    ASPNETCORE_ENVIRONMENT=Development dotnet run --project backend/src/Makej.Api --no-launch-profile -- --urls http://127.0.0.1:5162

Check http://127.0.0.1:5162/api/health. Development OpenAPI is available at /openapi/v1.json. Stop the local database with docker compose down (retains data). Do not use down -v unless intentionally deleting local data.

## Status

Private preparation snapshot. CI status and local reproducibility must be verified before publication; final documentation, roadmap, authorship disclosure and evaluation terms are pending owner approval. No public release or license grant is implied.
