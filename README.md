# Makej — Voice-assisted job management | .NET & AI Engineering Portfolio

Makej helps small trade and construction crews keep track of jobs and tasks. A user can fill in a form, or say what they need and confirm the proposal the application prepares.

[![Backend CI](https://github.com/itsmeLukas/makej-demo/actions/workflows/backend-ci.yml/badge.svg?branch=main)](https://github.com/itsmeLukas/makej-demo/actions/workflows/backend-ci.yml)
[![Frontend CI](https://github.com/itsmeLukas/makej-demo/actions/workflows/frontend-ci.yml/badge.svg?branch=main)](https://github.com/itsmeLukas/makej-demo/actions/workflows/frontend-ci.yml)

**Status:** a full-stack demo that runs locally, with one account and synthetic data. It is not deployed and not ready for production. This repository is a reviewed snapshot of a privately developed product.

## The problem

Makej is aimed at crews of roughly 2–10 people who coordinate work by phone, chat and memory. Its working assumption is that details get lost this way and that filling in forms on a building site is too slow. The project explores whether a short spoken command can replace the form without letting an AI model change business data on its own.

The user interface and the voice commands are in Czech, the language of the target users. Code and documentation are in English.

## Technology

| Area | Stack |
| --- | --- |
| Backend | .NET 10, ASP.NET Core Minimal APIs, EF Core, PostgreSQL 17, ASP.NET Core Identity |
| Frontend | React 19, TypeScript, Vite, React Router, React Hook Form, Axios |
| AI | Microsoft.Extensions.AI with Anthropic Claude for structured output, OpenAI speech-to-text, browser speech synthesis |
| Testing | xUnit, WebApplicationFactory, Testcontainers, Vitest, Testing Library, MSW |
| CI | GitHub Actions: dependency audit, builds, lint and automated tests |

## The AI command workflow

`CreateJob` is the only implemented AI action. The model turns text into a structured result. Ordinary C# code validates it, stores it as a proposal and, after the user confirms, creates the job.

```mermaid
flowchart TD
    Voice["Push-to-talk recording"] --> STT["Speech-to-text"]
    STT --> Text["Editable text"]
    Typed["Typed command"] --> Text
    Text -->|"User submits"| LLM["Claude: structured CommandResult"]
    LLM --> Check{"C# validation"}
    Check -->|"Not one clear CreateJob"| Message["Explanation, nothing stored"]
    Check -->|"Valid CreateJob"| Proposal[("Pending proposal, 10 minutes")]
    Proposal -->|"User cancels"| Cancelled["Cancelled, no job"]
    Proposal -->|"User confirms"| Commit["One transaction: confirm proposal + create job"]
```

- **The user stays in control.** The transcript is editable and is never submitted automatically. Nothing is created without an explicit confirmation in the UI.
- **The model only proposes.** It gets no tools and no database access. Confirmation uses the stored proposal and makes no AI call.
- **Confirming twice is safe.** Repeating the request returns the job created the first time.
- **Concurrent requests are safe.** The proposal status is an optimistic concurrency token, so only one competing confirm or cancel can win.
- **Writes are atomic.** The job and the confirmed proposal are saved together or not at all.

## Explore the code

- [Architecture](docs/architecture.md): structure, security, AI integration and testing, with links to the source.
- [Engineering journey](docs/engineering-journey.md): what was tried, what failed and what changed.
- [Architecture decisions](docs/decisions/README.md): short records of the main trade-offs.
- [Roadmap](docs/roadmap.md): what is implemented, tested as an experiment, planned or only being considered.
- [API examples](demo.http): sign-in, CSRF and job/task requests.

Good places to start: [confirming a proposal](backend/src/Makej.Api/Features/AiProposals/ConfirmAiProposal/ConfirmAiProposalEndpoint.cs), its [concurrency and rollback tests](backend/tests/Makej.Api.Tests/Features/AiProposals/AiProposalEndpointTests.cs), and the [command interpreter](backend/src/Makej.Api/Features/AiCommands/CommandInterpreter.cs).

## Quick start

You need the .NET 10 SDK, Node.js 24, Docker with Compose, and Chrome or Firefox. Run the commands in a POSIX shell from the repository root. AI credentials are not needed for this part.

### 1. Database

```sh
test -e .env || cp .env.example .env
# Edit .env and replace CHANGE_ME with your own local password before continuing.
docker compose up -d --wait
```

The database listens only on `127.0.0.1:5434` and uses its own Compose project and volume.

### 2. Configuration and migrations

Use the same database password here. Quote it according to Npgsql connection-string rules if it contains special characters.

```sh
dotnet tool restore --tool-manifest dotnet-tools.json
dotnet restore Makej.slnx
dotnet user-secrets set "ConnectionStrings:PostgresConnection" \
  "Host=127.0.0.1;Port=5434;Database=makej_demo;Username=makej_demo;Password=REPLACE_WITH_LOCAL_PASSWORD" \
  --project backend/src/Makej.Api
ASPNETCORE_ENVIRONMENT=Development dotnet ef database update --project backend/src/Makej.Api
```

### 3. Demo user

There is no registration page and no default account. Choose a user name and a password of at least 15 characters that you do not use anywhere else:

```sh
dotnet user-secrets set "Provisioning:UserName" "REPLACE_WITH_USER_NAME" --project backend/src/Makej.Api
dotnet user-secrets set "Provisioning:Password" "REPLACE_WITH_LONG_PASSWORD" --project backend/src/Makej.Api
dotnet run --project backend/src/Makej.Api --launch-profile https -- --provision-user=true
dotnet user-secrets remove "Provisioning:Password" --project backend/src/Makej.Api
```

The third command creates the user and exits. It works only in the Development environment and does not change an existing user.

### 4. Backend

Authentication cookies require HTTPS, so create and trust the ASP.NET Core development certificate, then use the HTTPS launch profile:

```sh
dotnet dev-certs https --trust
dotnet run --project backend/src/Makej.Api --launch-profile https
```

### 5. Frontend

In a second terminal:

```sh
cd frontend
npm ci
npm run dev
```

Open [http://localhost:5173](http://localhost:5173) and sign in. Vite forwards `/api` to the backend at `https://localhost:7156`. The two parts run separately; the API does not serve the React build. Older versions of Safari may refuse the secure cookies on `http://localhost`.

Stop both processes with Ctrl+C and the database with `docker compose down`. The data stays in the Docker volume.

### Optional: AI commands

> **Live AI calls can cost money.** Each transcription and each submitted command is a request billed by the provider. Use your own keys and set a spending limit. Recordings go to OpenAI and submitted text goes to Anthropic, so use synthetic data only.

```sh
dotnet user-secrets set "Anthropic:ApiKey" "YOUR_KEY" --project backend/src/Makej.Api
dotnet user-secrets set "OpenAI:ApiKey" "YOUR_KEY" --project backend/src/Makej.Api
```

Restart the backend and open **AI asistent** in the application:

1. Hold the microphone button and speak, or type a command, for example *Založ zakázku Rekonstrukce koupelny* ("Create a job called Bathroom renovation").
2. Check and edit the transcript, then submit it with **Odeslat**.
3. Review the proposal. The browser reads it aloud if it has a Czech voice; the text is always on the screen.
4. Choose **Potvrdit** to create the job or **Zrušit** to cancel.

Typed commands need only the Anthropic key. Voice input also needs the OpenAI key.

Without keys, the application starts and sign-in, jobs and tasks work normally. Only the AI requests fail: the API returns a generic HTTP 500, the UI shows an error and nothing is saved.

## Automated tests

```sh
# Backend: needs Docker, starts its own PostgreSQL containers
dotnet test Makej.slnx --configuration Release

# Frontend: run in frontend/
npm run lint
npm test
npm run build
```

AI providers are replaced with fakes, so neither the tests nor CI need credentials or make paid requests. The tests check how the application handles model output, not how good a live model is.

## AI-assisted engineering

Makej is developed by Lukáš Halouzka with substantial help from AI tools.

- **Lukáš** primarily implements and owns the backend application logic, domain behavior, EF Core model and migrations. He makes the technical decisions, reviews changes, and is responsible for understanding the code and for every merge.
- **ChatGPT, Codex and Claude** help with architecture discussions, routine tests, code review and documentation. Claude implemented the frontend and selected backend work, such as the speech-to-text endpoint.

Work starts from written requirements and issues, and important decisions are recorded as ADRs. Changes go through feature branches, pull requests, code review, automated tests and CI, followed by manual checks and fixes.

## Limitations

- Local demo only. There is no tenant isolation: every signed-in account can see and change all jobs. Only AI proposals belong to a specific user.
- No production deployment, monitoring or complete security audit.
- Tasks can be assigned to crew members, but there is no screen or endpoint for adding them, so the list is empty in a new database.
- The browser limits recordings to 60 seconds. The server limits file size, not exact duration.
- Lists are not paginated.

## Licensing and availability

Copyright © 2026 Lukáš Halouzka. All rights reserved.

This repository is provided for portfolio demonstration and technical evaluation. You may clone, build, run, test and locally modify the code solely for evaluation purposes.

Commercial use, production deployment and redistribution outside the permissions granted by GitHub's Terms of Service or applicable law require prior written permission.

This project is not open source. Third-party dependencies remain subject to their respective licenses.
