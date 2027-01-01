# Engineering journey

Makej started in November 2026 as a local backend prototype and grew into a full-stack demo. This page describes the main steps, including the ones that did not work out. The experiments below are history. Their code is not part of this repository, and their results say nothing about the performance of the current application.

## 1. Backend foundation

The first version covered jobs and tasks: Minimal APIs organized by feature, domain rules, EF Core with PostgreSQL, and integration tests against a real database. Error handling, structured logging, automatic timestamps and CI followed.

Testing against real PostgreSQL from the start paid off later, when concurrency and rollback had to be proven rather than assumed.

## 2. Azure smoke deployment

In December 2026 the API was deployed by hand to Azure App Service with a managed PostgreSQL database. The environment was closed to the public and used synthetic data. The goal was to learn what changes between a laptop and the cloud.

The health endpoint worked, but the first request that needed the database returned HTTP 500. The investigation went layer by layer:

- The name of the database server resolved correctly from inside the application container.
- The TCP connection timed out from the container but worked from the developer's machine, so the problem was in the network, not in the code.
- The application was using an outbound address that the database firewall did not allow.

After the firewall rules were corrected, reading and writing data worked. Three lessons remained: a health check that does not touch the database does not show that the application is ready, connectivity has to be tested from where the application runs, and the application's database account should have only the permissions it needs.

This was a smoke test, not a production deployment. This repository contains no cloud configuration.

## 3. Realtime voice experiment

The first voice prototype used a live, two-way conversation. Audio went directly between the browser and the AI provider over WebRTC, while the backend controlled the session, including its time limit.

The transport worked, and the server could end a call on its own. The prototype was closed before business actions or a full evaluation were added, because it had shown enough to question the approach:

| Concern | What was observed |
| --- | --- |
| Czech-language experience | The assistant understood simple Czech, but its pronunciation sounded unnatural. |
| Audio | Playback was fine with headphones. Through the laptop's built-in speakers it was choppy and hard to use. The cause was not confirmed. |
| Complexity | WebRTC, a second server connection, interruptions, deadlines and cleanup were a lot of machinery for one short command. |
| Testability | Conversations are hard to repeat exactly, so automated checks covered the session lifecycle more than the user experience. |
| Cost | A live session is billed for the conversation, which did not fit short commands well. |

## 4. Authentication and reliable business operations

Before any AI output could lead to a database write, the application needed a secure base. This step added cookie authentication with ASP.NET Core Identity, CSRF protection for every write, account lockout and rate limiting.

Next came AI proposals, built and tested before a model was connected. A proposal has an owner, an expiration time and a final state. Confirming it creates exactly one job, even when two requests arrive together or the database rejects the first attempt.

## 5. Turn-based AI commands

A separate experiment then tested a simpler flow on a small set of Czech commands: record, transcribe, get a structured result, confirm. The models sometimes asked for clarification when it was not needed, but did not invent names. Transcription was the weakest step, which is why the transcript in Makej can be edited before it is submitted.

The result is the current [`CreateJob` workflow](architecture.md#ai-commands). Compared with the realtime prototype, each step has a clear input and output and can be tested on its own. The cost is a less natural interaction: it is a command, not a conversation. [Decision 004](decisions/004-turn-based-ai-commands.md) records the reasoning.
