# 002 — PostgreSQL integration tests

**Status:** implemented in this snapshot.

**Context:** In-memory substitutes cannot fully exercise PostgreSQL SQL translation, relational constraints, migrations or actual persistence behavior.

**Decision:** Keep domain unit tests and use xUnit, WebApplicationFactory and PostgreSQL Testcontainers for database-backed integration coverage. Run the tests in CI with Docker.

**Trade-offs:** Tests exercise a real database provider and HTTP behavior, at the cost of container startup, a Docker dependency and more runtime than pure unit tests. A passing integration suite does not establish production performance or security.

**Evidence:** The test project's Infrastructure, Persistence, Data and Features folders, and the Backend CI workflow.
