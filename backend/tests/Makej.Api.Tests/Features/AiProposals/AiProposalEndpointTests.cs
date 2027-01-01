using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Makej.Api.Data;
using Makej.Api.Features.AiProposals.ConfirmAiProposal;
using Makej.Api.Models.AiProposals;
using Makej.Api.Tests.Infrastructure;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Makej.Api.Tests.Features.AiProposals;

public class AiProposalEndpointTests : IClassFixture<PostgreSqlFixture>, IDisposable
{
    private readonly PostgreSqlFixture _fixture;
    private readonly FakeTimeProvider _clock = new(
        DateTimeOffset.FromUnixTimeSeconds(DateTimeOffset.UtcNow.ToUnixTimeSeconds()));
    private readonly MakejWebApplicationFactory _factory;

    public AiProposalEndpointTests(PostgreSqlFixture fixture)
    {
        _fixture = fixture;
        _factory = new MakejWebApplicationFactory(fixture.ConnectionString, _clock);
    }

    public void Dispose() => _factory.Dispose();

    [Fact]
    public async Task Confirm_WithPendingProposal_CreatesExactlyOneJobAndReturnsSameIdOnReplay()
    {
        var owner = await TestAuthentication.CreateUserAsync(_factory);
        using var client = await SignInAsync(_factory, owner);
        var proposal = await SeedProposalAsync(owner.Id);
        await AssertPersistedAsync(proposal, AiProposalStatus.Pending, null);

        using var first = await client.PostAsync(Url(proposal.Id, "confirm"), null);
        var firstResult = await ReadConfirmedAsync(first);
        await AssertPersistedAsync(proposal, AiProposalStatus.Confirmed, firstResult.CreatedEntityId);

        // Even after the original proposal expires, replay returns the persisted result.
        _clock.Advance(TimeSpan.FromMinutes(10));
        using var replay = await client.PostAsync(Url(proposal.Id, "confirm"), null);
        Assert.Equal(firstResult, await ReadConfirmedAsync(replay));

        using var cancel = await client.PostAsync(Url(proposal.Id, "cancel"), null);
        Assert.Equal(HttpStatusCode.Conflict, cancel.StatusCode);
        await AssertPersistedAsync(proposal, AiProposalStatus.Confirmed, firstResult.CreatedEntityId);
    }

    [Fact]
    public async Task Cancel_WithPendingProposal_IsIdempotentAndPreventsConfirmation()
    {
        var owner = await TestAuthentication.CreateUserAsync(_factory);
        using var client = await SignInAsync(_factory, owner);
        var proposal = await SeedProposalAsync(owner.Id);

        using var first = await client.PostAsync(Url(proposal.Id, "cancel"), null);
        Assert.Equal(HttpStatusCode.NoContent, first.StatusCode);
        using var replay = await client.PostAsync(Url(proposal.Id, "cancel"), null);
        Assert.Equal(HttpStatusCode.NoContent, replay.StatusCode);
        using var confirm = await client.PostAsync(Url(proposal.Id, "confirm"), null);
        Assert.Equal(HttpStatusCode.Conflict, confirm.StatusCode);

        await AssertPersistedAsync(proposal, AiProposalStatus.Cancelled, null);
    }

    [Fact]
    public async Task Confirm_AtExpiryBoundary_ReturnsConflictAndCanStillBeCancelled()
    {
        var owner = await TestAuthentication.CreateUserAsync(_factory);
        using var client = await SignInAsync(_factory, owner);
        var proposal = await SeedProposalAsync(owner.Id);
        _clock.Advance(TimeSpan.FromMinutes(10));

        using var confirm = await client.PostAsync(Url(proposal.Id, "confirm"), null);
        Assert.Equal(HttpStatusCode.Conflict, confirm.StatusCode);
        await AssertPersistedAsync(proposal, AiProposalStatus.Pending, null);

        using var cancel = await client.PostAsync(Url(proposal.Id, "cancel"), null);
        Assert.Equal(HttpStatusCode.NoContent, cancel.StatusCode);
        await AssertPersistedAsync(proposal, AiProposalStatus.Cancelled, null);
    }

    [Theory]
    [InlineData("confirm")]
    [InlineData("cancel")]
    public async Task ProposalAction_WithForeignOrMissingProposal_ReturnsNotFound(string action)
    {
        var owner = await TestAuthentication.CreateUserAsync(_factory);
        var other = await TestAuthentication.CreateUserAsync(_factory);
        using var client = await SignInAsync(_factory, other);
        var proposal = await SeedProposalAsync(owner.Id);

        using var foreign = await client.PostAsync(Url(proposal.Id, action), null);
        Assert.Equal(HttpStatusCode.NotFound, foreign.StatusCode);
        using var missing = await client.PostAsync(Url(Guid.NewGuid(), action), null);
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);

        await AssertPersistedAsync(proposal, AiProposalStatus.Pending, null);
    }

    [Theory]
    [InlineData("confirm")]
    [InlineData("cancel")]
    public async Task ProposalAction_WhenAnonymous_ReturnsUnauthorizedWithoutWrites(string action)
    {
        var owner = await TestAuthentication.CreateUserAsync(_factory);
        using var client = TestAuthentication.CreateClient(_factory);
        var proposal = await SeedProposalAsync(owner.Id);
        await TestAuthentication.RefreshCsrfTokenAsync(client);

        using var response = await client.PostAsync(Url(proposal.Id, action), null);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        await AssertPersistedAsync(proposal, AiProposalStatus.Pending, null);
    }

    [Theory]
    [InlineData("confirm", false)]
    [InlineData("confirm", true)]
    [InlineData("cancel", false)]
    [InlineData("cancel", true)]
    public async Task ProposalAction_WithoutValidCsrf_ReturnsBadRequestWithoutWrites(string action, bool invalidToken)
    {
        var owner = await TestAuthentication.CreateUserAsync(_factory);
        using var client = await SignInAsync(_factory, owner);
        var proposal = await SeedProposalAsync(owner.Id);
        client.DefaultRequestHeaders.Remove(TestAuthentication.CsrfHeader);
        if (invalidToken)
            client.DefaultRequestHeaders.Add(TestAuthentication.CsrfHeader, "invalid-token");

        using var response = await client.PostAsync(Url(proposal.Id, action), null);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        await AssertPersistedAsync(proposal, AiProposalStatus.Pending, null);
    }

    [Fact]
    public async Task Confirm_WithConcurrentRequests_ReturnsSameIdAndCreatesExactlyOneJob()
    {
        var owner = await TestAuthentication.CreateUserAsync(_factory);
        var proposal = await SeedProposalAsync(owner.Id);
        var barrier = new ProposalSaveBarrier(proposal.Id);
        using var factory = CreateConcurrentFactory(barrier);
        using var firstClient = await SignInAsync(factory, owner);
        using var secondClient = await SignInAsync(factory, owner);

        var responses = await Task.WhenAll(
            firstClient.PostAsync(Url(proposal.Id, "confirm"), null),
            secondClient.PostAsync(Url(proposal.Id, "confirm"), null));
        using var first = responses[0];
        using var second = responses[1];

        Assert.Equal(2, barrier.Arrivals);
        var result = await ReadConfirmedAsync(first);
        Assert.Equal(result, await ReadConfirmedAsync(second));
        await AssertPersistedAsync(proposal, AiProposalStatus.Confirmed, result.CreatedEntityId);
    }

    [Fact]
    public async Task ConfirmAndCancel_WhenConcurrent_OnlyOneTransitionSucceeds()
    {
        var owner = await TestAuthentication.CreateUserAsync(_factory);
        var proposal = await SeedProposalAsync(owner.Id);
        var barrier = new ProposalSaveBarrier(proposal.Id);
        using var factory = CreateConcurrentFactory(barrier);
        using var firstClient = await SignInAsync(factory, owner);
        using var secondClient = await SignInAsync(factory, owner);

        var responses = await Task.WhenAll(
            firstClient.PostAsync(Url(proposal.Id, "confirm"), null),
            secondClient.PostAsync(Url(proposal.Id, "cancel"), null));
        using var confirm = responses[0];
        using var cancel = responses[1];

        Assert.Equal(2, barrier.Arrivals);
        if (confirm.StatusCode == HttpStatusCode.OK)
        {
            var result = await ReadConfirmedAsync(confirm);
            Assert.Equal(HttpStatusCode.Conflict, cancel.StatusCode);
            await AssertPersistedAsync(proposal, AiProposalStatus.Confirmed, result.CreatedEntityId);
        }
        else
        {
            Assert.Equal(HttpStatusCode.Conflict, confirm.StatusCode);
            Assert.Equal(HttpStatusCode.NoContent, cancel.StatusCode);
            await AssertPersistedAsync(proposal, AiProposalStatus.Cancelled, null);
        }
    }

    [Fact]
    public async Task Cancel_WithConcurrentRequests_ReturnsNoContentForBothWithoutCreatingJob()
    {
        var owner = await TestAuthentication.CreateUserAsync(_factory);
        var proposal = await SeedProposalAsync(owner.Id);
        var barrier = new ProposalSaveBarrier(proposal.Id);
        using var factory = CreateConcurrentFactory(barrier);
        using var firstClient = await SignInAsync(factory, owner);
        using var secondClient = await SignInAsync(factory, owner);

        var responses = await Task.WhenAll(
            firstClient.PostAsync(Url(proposal.Id, "cancel"), null),
            secondClient.PostAsync(Url(proposal.Id, "cancel"), null));
        using var first = responses[0];
        using var second = responses[1];

        Assert.Equal(2, barrier.Arrivals);
        Assert.Equal(HttpStatusCode.NoContent, first.StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, second.StatusCode);
        await AssertPersistedAsync(proposal, AiProposalStatus.Cancelled, null);
    }

    [Fact]
    public async Task Confirm_WhenDatabaseRejectsJob_RollsBackProposalAndAllowsRetry()
    {
        var owner = await TestAuthentication.CreateUserAsync(_factory);
        using var client = await SignInAsync(_factory, owner);
        var proposal = await SeedProposalAsync(owner.Id, "Rollback test job");
        await using var db = _fixture.CreateDbContext();

        // A real PostgreSQL constraint makes the INSERT fail within SaveChanges.
        // It exists only in this test class's isolated database.
        await db.Database.ExecuteSqlRawAsync(
            """ALTER TABLE "Jobs" ADD CONSTRAINT "CK_Test_RejectAiJob" CHECK ("Name" <> 'Rollback test job')""");
        try
        {
            using var failed = await client.PostAsync(Url(proposal.Id, "confirm"), null);
            Assert.Equal(HttpStatusCode.InternalServerError, failed.StatusCode);
            await AssertPersistedAsync(proposal, AiProposalStatus.Pending, null);
        }
        finally
        {
            await db.Database.ExecuteSqlRawAsync(
                """ALTER TABLE "Jobs" DROP CONSTRAINT "CK_Test_RejectAiJob";""");
        }

        using var retry = await client.PostAsync(Url(proposal.Id, "confirm"), null);
        var result = await ReadConfirmedAsync(retry);
        await AssertPersistedAsync(proposal, AiProposalStatus.Confirmed, result.CreatedEntityId);
    }

    private async Task<AiProposal> SeedProposalAsync(Guid ownerId, string? name = null)
    {
        var proposal = new AiProposal(ownerId, name ?? $"AI job {Guid.NewGuid():N}",
            "AI proposal description", _clock.GetUtcNow().UtcDateTime);
        await using var db = _fixture.CreateDbContext();
        db.AiProposals.Add(proposal);
        await db.SaveChangesAsync();
        return proposal;
    }

    private async Task AssertPersistedAsync(AiProposal original, AiProposalStatus status, Guid? createdId)
    {
        await using var db = _fixture.CreateDbContext();
        var persisted = await db.AiProposals.AsNoTracking().SingleAsync(p => p.Id == original.Id);
        Assert.Equal(original.OwnerUserId, persisted.OwnerUserId);
        Assert.Equal(original.ActionType, persisted.ActionType);
        Assert.Equal(original.Name, persisted.Name);
        Assert.Equal(original.Description, persisted.Description);
        Assert.Equal(original.CreatedAt, persisted.CreatedAt);
        Assert.Equal(original.ExpiresAt, persisted.ExpiresAt);
        Assert.Equal(original.CreatedAt.AddMinutes(10), persisted.ExpiresAt);
        Assert.Equal(status, persisted.Status);
        Assert.Equal(createdId, persisted.CreatedEntityId);

        var jobs = await db.Jobs.AsNoTracking().Where(j => j.Name == original.Name).ToListAsync();
        if (createdId is { } id)
        {
            var job = Assert.Single(jobs);
            Assert.Equal(id, job.Id);
            Assert.Equal(original.Description, job.Description);
        }
        else
        {
            Assert.Empty(jobs);
        }
    }

    private static async Task<ConfirmAiProposalResponse> ReadConfirmedAsync(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var json = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("CreateJob", json.GetProperty("actionType").GetString());

        var result = json.Deserialize<ConfirmAiProposalResponse>(TestApiJson.Options);
        Assert.NotNull(result);
        Assert.NotEqual(Guid.Empty, result.CreatedEntityId);
        Assert.Equal(AiActionType.CreateJob, result.ActionType);
        return result;
    }

    private static string Url(Guid id, string action) => $"/api/ai/proposals/{id}/{action}";

    private static async Task<HttpClient> SignInAsync(WebApplicationFactory<Program> factory,
        TestAuthentication.TestUser user)
    {
        var client = TestAuthentication.CreateClient(factory);
        try
        {
            await TestAuthentication.SignInAsync(client, user);
            return client;
        }
        catch
        {
            client.Dispose();
            throw;
        }
    }

    private WebApplicationFactory<Program> CreateConcurrentFactory(ProposalSaveBarrier barrier) =>
        _factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.ConfigureDbContext<MakejDbContext>(options => options.AddInterceptors(barrier))));

    private sealed class ProposalSaveBarrier(Guid proposalId) : SaveChangesInterceptor
    {
        private readonly TaskCompletionSource<bool> _bothReady = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int _arrivals;
        public int Arrivals => Volatile.Read(ref _arrivals);

        public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData, InterceptionResult<int> result,
            CancellationToken cancellationToken = default)
        {
            // Synchronize only the two pending-to-terminal changes, not authentication or seed writes.
            if (eventData.Context?.ChangeTracker.Entries<AiProposal>().Any(entry =>
                    entry.Entity.Id == proposalId && entry.State == EntityState.Modified
                    && entry.Property(p => p.Status).OriginalValue == AiProposalStatus.Pending) == true)
            {
                if (Interlocked.Increment(ref _arrivals) == 2)
                    _bothReady.TrySetResult(true);

                await _bothReady.Task.WaitAsync(TimeSpan.FromSeconds(15), cancellationToken);
            }
            return result;
        }
    }
}
