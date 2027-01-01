# Roadmap

This page separates what works in this repository from what was only tested or is being considered. Plans are not delivery promises, and future product work will not automatically be published here.

## Implemented

Available in this repository:

- Jobs and tasks: create, list, view and edit; complete tasks and assign them to existing crew members.
- Sign-in, sign-out, CSRF protection, account lockout and rate limiting.
- React web client for jobs, tasks and AI commands.
- One AI business action, `CreateJob`, by text or voice, with an editable transcript, a stored proposal and explicit confirmation.
- Optional reading of the proposal by the browser.
- Automated backend and frontend tests in CI.

## Experimentally validated

Tried in separate experiments. Not part of this repository:

- A closed Azure smoke deployment with a managed PostgreSQL database.
- Transport and server-side session control for realtime voice, later replaced by turn-based commands.

## Planned

Intended product work, not implemented:

- Tenant isolation, team membership and roles.
- Production deployment with the related security review and monitoring.
- A second AI action for creating tasks.
- A repeatable evaluation of AI commands on a fixed set of scenarios.
- A server-side check of recording length.

## Exploratory

Ideas to evaluate, with no commitment:

- Retrieval-augmented generation (RAG), embeddings and vector databases.
- Further AI actions and a second model provider.
- Realtime conversation for hands-free use.
