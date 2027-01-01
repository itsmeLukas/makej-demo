# Architecture

Makej is a modular monolith: one ASP.NET Core API organized by feature, one PostgreSQL database and a separate React client. It is small on purpose. There is no message broker, no generic repository layer and no service split.

## Overview

| Part | Location | Responsibility |
| --- | --- | --- |
| API features | [`Features/`](../backend/src/Makej.Api/Features) | One folder per use case: endpoint, request and response |
| Domain | [`Models/`](../backend/src/Makej.Api/Models) | State, validation rules and explicit state changes |
| Persistence | [`Data/`](../backend/src/Makej.Api/Data) | EF Core mapping, migrations and timestamp interceptor |
| Shared code | [`Shared/`](../backend/src/Makej.Api/Shared) | Error handling and CSRF validation |
| Composition | [`Program.cs`](../backend/src/Makej.Api/Program.cs) | Services, middleware and endpoint registration |
| Web client | [`frontend/src/`](../frontend/src) | React features, API client and shared components |

Endpoints are Minimal APIs with typed results. They use the EF Core context directly, and domain methods perform the state changes. Reads use `AsNoTracking` and project to response types. [Decision 001](decisions/001-vertical-slices.md) explains the trade-off.

Unexpected errors go through a [global exception handler](../backend/src/Makej.Api/Shared/ErrorHandling/GlobalExceptionHandler.cs). It returns a generic ProblemDetails response and logs a trace ID and exception type, not the request content.

## Frontend

The client follows the same feature layout: [jobs](../frontend/src/features/jobs), [tasks](../frontend/src/features/jobTasks), [authentication](../frontend/src/features/auth) and [AI commands](../frontend/src/features/aiCommands).

A single [API client](../frontend/src/api/client.ts) adds the CSRF token to writes and turns HTTP errors into a small set of typed errors. It never repeats a write automatically. During development, the [Vite proxy](../frontend/vite.config.ts) forwards `/api` to the HTTPS backend, so the browser sees one origin. The API does not serve the built frontend.

## Authentication and request security

- ASP.NET Core Identity stores users in PostgreSQL. Sign-in creates an HttpOnly, Secure cookie that is valid for eight hours without sliding renewal.
- A fallback authorization policy requires a signed-in user everywhere except the health, sign-in and CSRF token endpoints.
- The security stamp is checked on every request. Signing out changes it, which ends all sessions of that account.
- Every write passes through one [antiforgery filter](../backend/src/Makej.Api/Shared/Security/CsrfValidationFilter.cs). A test fails if a new write endpoint is registered outside the protected group.
- Five failed sign-ins lock the account for five minutes. Sign-in is also limited to ten requests per minute per IP address, and so are the two AI command endpoints together.
- The [demo user](../backend/src/Makej.Api/Features/Auth/Provisioning/UserProvisioner.cs) comes from local configuration and can be created only in Development.

The [authentication tests](../backend/tests/Makej.Api.Tests/Features/Auth/AuthenticationEndpointTests.cs) cover these rules. There is no tenant isolation: signed-in users share all jobs and tasks.

## Persistence

[`MakejDbContext`](../backend/src/Makej.Api/Data/MakejDbContext.cs) defines relationships, lengths and the concurrency token. The schema changes only through [migrations](../backend/src/Makej.Api/Data/Migrations), which are applied explicitly and never at application startup. An [interceptor](../backend/src/Makej.Api/Data/Interceptors/AuditingInterceptor.cs) keeps job and task timestamps consistent, as described in [decision 003](decisions/003-entity-auditing.md).

## AI commands

### From voice to text

The [transcription endpoint](../backend/src/Makej.Api/Features/AiCommands/TranscribeCommand/TranscribeCommandEndpoint.cs) accepts WebM or MP4 audio between 1 KB and 2 MB. It detects the format from the content, not from the file name, and sends the audio to the speech-to-text provider. The application does not store or log audio or transcripts. The text goes back to the browser, where the user can edit it.

### From text to a structured result

The [command interpreter](../backend/src/Makej.Api/Features/AiCommands/CommandInterpreter.cs) uses the `IChatClient` abstraction from Microsoft.Extensions.AI and requests a typed [`CommandResult`](../backend/src/Makej.Api/Features/AiCommands/CommandResult.cs) with a JSON schema. The possible outcomes are `CreateJob`, `NeedsClarification`, `Unsupported` and `MultipleActions`.

- The [system prompt](../backend/src/Makej.Api/Features/AiCommands/CommandPrompt.cs) limits the scope and treats user text as untrusted. This lowers the risk of prompt injection, but the real protection is that the model has no tools and cannot write anything.
- Input length, output tokens and response time are limited. Failed provider calls are not retried automatically.
- Incomplete or invalid model output returns HTTP 502, and a timeout returns 504. Neither creates a proposal.

The Anthropic setup is in [one factory](../backend/src/Makej.Api/Features/AiCommands/AnthropicChatClientFactory.cs). The provider boundary is small, but the endpoint still handles Anthropic exceptions, so changing the provider would need some code changes.

### Proposal lifecycle

The [interpret endpoint](../backend/src/Makej.Api/Features/AiCommands/InterpretCommand/InterpretCommandEndpoint.cs) checks the result again in C# and saves an [`AiProposal`](../backend/src/Makej.Api/Models/AiProposals/AiProposal.cs).

| State | Meaning |
| --- | --- |
| Pending | Can be confirmed for ten minutes. An expired proposal can only be cancelled. |
| Confirmed | Final. Keeps the ID of the created job. |
| Cancelled | Final. No job was created. |

A proposal belongs to the user who created it. Another user gets 404, the same as for a proposal that does not exist. Its content cannot be edited; the user cancels it and submits a new command.

### Confirming exactly once

[Confirmation](../backend/src/Makej.Api/Features/AiProposals/ConfirmAiProposal/ConfirmAiProposalEndpoint.cs) is ordinary business code with no AI call:

1. Load the proposal by ID and owner, then check its state and expiration.
2. Create the job and mark the proposal as confirmed in memory.
3. Save both with one `SaveChangesAsync`, which EF Core runs in one transaction.

`Status` is an EF Core concurrency token, so the update succeeds only if the status is still the one that was read. If another request won, this one saves nothing, reloads the proposal and returns the existing job ID when it was confirmed, or 409 when it was cancelled. Repeating a successful confirmation returns the same job ID.

## Testing

| Level | What it covers |
| --- | --- |
| [Domain tests](../backend/tests/Makej.Api.Tests/Models) | Rules for jobs, tasks and crew members |
| [API and persistence tests](../backend/tests/Makej.Api.Tests/Features) | Real HTTP pipeline and a real PostgreSQL container |
| [Proposal tests](../backend/tests/Makej.Api.Tests/Features/AiProposals/AiProposalEndpointTests.cs) | Ownership, expiration, repeated and concurrent requests, rollback after a database error |
| [AI tests](../backend/tests/Makej.Api.Tests/Features/AiCommands) | Request schema, invalid output, timeouts and provider errors with fake HTTP responses or chat clients |
| [Frontend tests](../frontend/src/features/aiCommands/aiCommands.test.tsx) | User flows in a simulated browser with a fake API, microphone and speech synthesis |

The concurrency tests hold two requests just before saving, so they always compete for the same proposal. The rollback test makes PostgreSQL reject the job, checks that the proposal is still pending, and then confirms it successfully.

Automated tests do not use a live model, a real microphone or a real browser. These need manual checks.
