# 003 — Entity timestamps at persistence

**Status:** implemented in this snapshot.

**Context:** Updating timestamps separately in every endpoint risks inconsistent behavior and omissions.

**Decision:** Entities implement IAuditableEntity. A shared EF Core SaveChangesInterceptor handles synchronous and asynchronous saves. New entities initialize CreatedAt in the domain model and set UpdatedAt to CreatedAt during insertion; modified tracked entities receive a UTC UpdatedAt using an injected TimeProvider.

**Trade-offs:** Timestamp behavior is centralized and testable. It depends on tracked SaveChanges operations; direct SQL or bulk updates that bypass SaveChanges do not automatically receive this behavior. This is entity timestamp tracking, not a full immutable audit trail.

**Evidence:** AuditingInterceptor, EntityAuditingTests and EntityAuditingMigrationTests.
