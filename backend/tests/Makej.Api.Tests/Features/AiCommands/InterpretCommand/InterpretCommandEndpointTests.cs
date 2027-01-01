using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Makej.Api.Features.AiCommands;
using Makej.Api.Features.AiCommands.InterpretCommand;
using Makej.Api.Models.AiProposals;
using Makej.Api.Tests.Infrastructure;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Time.Testing;

namespace Makej.Api.Tests.Features.AiCommands.InterpretCommand;

public sealed class InterpretCommandEndpointTests : IClassFixture<PostgreSqlFixture>, IDisposable
{
    private const string Url = "/api/ai/commands/interpret";
    private const string Command = "Založ zakázku Rekonstrukce koupelny.";
    private readonly PostgreSqlFixture _fixture;
    private readonly FakeTimeProvider _clock = new(
        DateTimeOffset.FromUnixTimeSeconds(DateTimeOffset.UtcNow.ToUnixTimeSeconds()));
    private readonly MakejWebApplicationFactory _factory;

    public InterpretCommandEndpointTests(PostgreSqlFixture fixture)
    {
        _fixture = fixture;
        _factory = new MakejWebApplicationFactory(fixture.ConnectionString, _clock);
    }

    public void Dispose() => _factory.Dispose();

    [Theory]
    [InlineData((string?)null)]
    [InlineData("  Výměna obkladů  ")]
    public async Task Interpret_WithValidCreateJob_PersistsOwnedProposalBeforeExplicitConfirmation(
        string? description)
    {
        const string name = "  Rekonstrukce koupelny  ";
        using var fake = RespondWith(JsonSerializer.Serialize(new
        {
            Outcome = "CreateJob",
            Name = name,
            Description = description
        }));
        using var factory = CreateFactory(fake);
        var owner = await TestAuthentication.CreateUserAsync(factory);
        using var client = TestAuthentication.CreateClient(factory);
        await TestAuthentication.SignInAsync(client, owner);
        var before = await CountsAsync();

        using var response = await PostAsync(client, Command);

        var result = await ReadOkAsync(response, CommandOutcome.CreateJob);
        Assert.True(result.ProposalId.HasValue);
        var proposalId = result.ProposalId.Value;
        Assert.NotEqual(Guid.Empty, proposalId);
        Assert.Equal(name.Trim(), result.Name);
        Assert.Equal(description?.Trim(), result.Description);
        Assert.Equal(_clock.GetUtcNow().UtcDateTime.AddMinutes(10), result.ExpiresAt);
        Assert.Equal(1, fake.Calls);
        Assert.Equal((before.Proposals + 1, before.Jobs), await CountsAsync());

        await using var db = _fixture.CreateDbContext();
        var proposal = await db.AiProposals.AsNoTracking().SingleAsync(p => p.Id == proposalId);
        Assert.Equal(owner.Id, proposal.OwnerUserId);
        Assert.Equal(AiActionType.CreateJob, proposal.ActionType);
        Assert.Equal(AiProposalStatus.Pending, proposal.Status);
        Assert.Null(proposal.CreatedEntityId);
        Assert.Equal(result.Name, proposal.Name);
        Assert.Equal(result.Description, proposal.Description);
        Assert.Equal(_clock.GetUtcNow().UtcDateTime, proposal.CreatedAt);
        Assert.Equal(result.ExpiresAt, proposal.ExpiresAt);

        // Only the separate confirm endpoint may create the actual job.
        using var confirmation = await client.PostAsync($"/api/ai/proposals/{proposalId}/confirm", null);
        Assert.Equal(HttpStatusCode.OK, confirmation.StatusCode);
        var confirmed = await db.AiProposals.AsNoTracking().SingleAsync(p => p.Id == proposalId);
        Assert.Equal(AiProposalStatus.Confirmed, confirmed.Status);
        Assert.True(confirmed.CreatedEntityId.HasValue);
        var job = await db.Jobs.AsNoTracking().SingleAsync(j => j.Id == confirmed.CreatedEntityId.Value);
        Assert.Equal(result.Name, job.Name);
        Assert.Equal(result.Description, job.Description);
        Assert.Equal((before.Proposals + 1, before.Jobs + 1), await CountsAsync());
        Assert.Equal(1, fake.Calls);
    }

    [Theory]
    [InlineData(CommandOutcome.NeedsClarification)]
    [InlineData(CommandOutcome.Unsupported)]
    [InlineData(CommandOutcome.MultipleActions)]
    public async Task Interpret_WithNonActionOutcome_ReturnsNoProposalAndDoesNotWrite(
        CommandOutcome outcome)
    {
        // Even if the model supplies irrelevant fields, the response exposes no
        // proposal and the backend never treats a non-action outcome as a write.
        using var fake = RespondWith(JsonSerializer.Serialize(new
        {
            Outcome = outcome.ToString(),
            Name = "Do not persist",
            Description = "Do not persist"
        }));
        using var factory = CreateFactory(fake);
        using var client = await TestAuthentication.CreateAuthenticatedClientAsync(factory);
        var before = await CountsAsync();

        using var response = await PostAsync(client, Command);

        var result = await ReadOkAsync(response, outcome);
        Assert.Null(result.ProposalId);
        Assert.Null(result.Name);
        Assert.Null(result.Description);
        Assert.Null(result.ExpiresAt);
        Assert.Equal(1, fake.Calls);
        Assert.Equal(before, await CountsAsync());
    }

    [Theory]
    [InlineData((string?)null)]
    [InlineData("")]
    [InlineData("   ")]
    public async Task Interpret_WithEmptyText_ReturnsBadRequestWithoutCallingAi(string? text)
    {
        using var fake = RespondWith("""{"Outcome":"CreateJob","Name":"Do not persist"}""");
        using var factory = CreateFactory(fake);
        using var client = await TestAuthentication.CreateAuthenticatedClientAsync(factory);
        var before = await CountsAsync();

        using var response = await PostAsync(client, text);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(0, fake.Calls);
        Assert.Equal(before, await CountsAsync());
    }

    [Theory]
    [InlineData(2000, 2001)]
    [InlineData(10, 11)]
    public async Task Interpret_WhenTextExceedsLimit_ReturnsBadRequestWithoutCallingAi(
        int limit, int length)
    {
        using var fake = RespondWith("""{"Outcome":"CreateJob","Name":"Do not persist"}""");
        using var factory = CreateFactory(fake, maxInputLength: limit);
        using var client = await TestAuthentication.CreateAuthenticatedClientAsync(factory);
        var before = await CountsAsync();

        using var response = await PostAsync(client, new string('x', length));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(0, fake.Calls);
        Assert.Equal(before, await CountsAsync());
    }

    [Fact]
    public async Task Interpret_WhenAnonymous_ReturnsUnauthorizedWithoutCallingAi()
    {
        using var fake = RespondWith("""{"Outcome":"CreateJob","Name":"Do not persist"}""");
        using var factory = CreateFactory(fake);
        using var client = TestAuthentication.CreateClient(factory);
        await TestAuthentication.RefreshCsrfTokenAsync(client);
        var before = await CountsAsync();

        using var response = await PostAsync(client, Command);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal(0, fake.Calls);
        Assert.Equal(before, await CountsAsync());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Interpret_WithoutValidCsrf_ReturnsBadRequestWithoutCallingAi(bool invalidToken)
    {
        using var fake = RespondWith("""{"Outcome":"CreateJob","Name":"Do not persist"}""");
        using var factory = CreateFactory(fake);
        using var client = await TestAuthentication.CreateAuthenticatedClientAsync(factory);
        client.DefaultRequestHeaders.Remove(TestAuthentication.CsrfHeader);
        if (invalidToken)
            client.DefaultRequestHeaders.Add(TestAuthentication.CsrfHeader, "invalid-token");
        var before = await CountsAsync();

        using var response = await PostAsync(client, Command);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(0, fake.Calls);
        Assert.Equal(before, await CountsAsync());
    }

    public static IEnumerable<object[]> InvalidModelResponses()
    {
        yield return ["not JSON"];
        yield return ["""{"Name":"Missing outcome"}"""];
        yield return ["""{"Outcome":"DeleteAll","Name":"Invalid outcome"}"""];
        yield return ["""{"Outcome":"CreateJob","Name":null}"""];
        yield return ["""{"Outcome":"CreateJob","Name":"   "}"""];
        yield return [JsonSerializer.Serialize(new { Outcome = "CreateJob", Name = new string('x', 101) })];
        yield return [JsonSerializer.Serialize(new
        {
            Outcome = "CreateJob",
            Name = "Invalid description",
            Description = new string('x', 1001)
        })];
    }

    [Theory]
    [MemberData(nameof(InvalidModelResponses))]
    public async Task Interpret_WithInvalidModelResult_ReturnsBadGatewayWithoutWrites(string json)
    {
        using var fake = RespondWith(json);
        using var factory = CreateFactory(fake);
        using var client = await TestAuthentication.CreateAuthenticatedClientAsync(factory);
        var before = await CountsAsync();

        using var response = await PostAsync(client, Command);

        await AssertProblemAsync(response, HttpStatusCode.BadGateway);
        Assert.Equal(1, fake.Calls);
        Assert.Equal(before, await CountsAsync());
    }

    [Fact]
    public async Task Interpret_WhenAnthropicRejectsRequest_ReturnsSafeBadGatewayWithoutRetry()
    {
        using var handler = new RateLimitedAnthropicHandler();
        using var httpClient = new HttpClient(handler);
        using var aiClient = AnthropicChatClientFactory.Create(new AiOptions
        {
            Provider = "Anthropic",
            Model = "claude-haiku-5-5",
            MaxInputLength = 2000,
            MaxOutputTokens = 1024,
            TimeoutSeconds = 10
        }, "fake-test-key", httpClient);
        var logs = new AiWarningLogProvider();
        using var factory = CreateFactory(aiClient, logProvider: logs);
        using var client = await TestAuthentication.CreateAuthenticatedClientAsync(factory);
        var before = await CountsAsync();

        using var response = await PostAsync(client, Command);

        await AssertProblemAsync(response, HttpStatusCode.BadGateway);
        Assert.DoesNotContain("private-provider-details", await response.Content.ReadAsStringAsync());
        var warning = Assert.Single(logs.Entries);
        Assert.Contains("AnthropicRateLimitException", warning.Message);
        Assert.DoesNotContain("private-provider-details", warning.Message);
        Assert.DoesNotContain(Command, warning.Message);
        Assert.Null(warning.Exception);
        Assert.Equal(1, handler.Calls);
        Assert.Equal(before, await CountsAsync());
    }

    [Fact]
    public async Task Interpret_WhenApplicationDeadlineExpires_ReturnsGatewayTimeoutWithoutWrites()
    {
        using var fake = new FakeChatClient(async token =>
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, token);
            throw new InvalidOperationException("The delay should have been cancelled.");
        });
        using var factory = CreateFactory(fake, timeoutSeconds: 1);
        using var client = await TestAuthentication.CreateAuthenticatedClientAsync(factory);
        var before = await CountsAsync();

        using var response = await PostAsync(client, Command).WaitAsync(TimeSpan.FromSeconds(10));

        await AssertProblemAsync(response, HttpStatusCode.GatewayTimeout);
        Assert.Equal(1, fake.Calls);
        Assert.Equal(before, await CountsAsync());
    }

    [Fact]
    public async Task Interpret_WhenSdkCancelsBeforeApplicationDeadline_ReturnsGatewayTimeoutWithoutWrites()
    {
        // The SDK's own timeout can race the linked application deadline.
        using var fake = new FakeChatClient(_ => Task.FromException<ChatResponse>(
            new TaskCanceledException("Simulated SDK timeout")));
        using var factory = CreateFactory(fake);
        using var client = await TestAuthentication.CreateAuthenticatedClientAsync(factory);
        var before = await CountsAsync();

        using var response = await PostAsync(client, Command);

        await AssertProblemAsync(response, HttpStatusCode.GatewayTimeout);
        Assert.Equal(1, fake.Calls);
        Assert.Equal(before, await CountsAsync());
    }

    [Fact]
    public async Task Interpret_WhenRateLimitExceeded_ReturnsTooManyRequestsWithoutCallingAiAgain()
    {
        using var fake = RespondWith("""{"Outcome":"NeedsClarification","Name":null,"Description":null}""");
        using var factory = CreateFactory(fake);
        using var client = await TestAuthentication.CreateAuthenticatedClientAsync(factory);
        var before = await CountsAsync();

        for (var i = 0; i < 10; i++)
        {
            using var allowed = await PostAsync(client, Command);
            Assert.Equal(HttpStatusCode.OK, allowed.StatusCode);
        }

        using var rejected = await PostAsync(client, Command);

        Assert.Equal(HttpStatusCode.TooManyRequests, rejected.StatusCode);
        Assert.Equal(10, fake.Calls);
        Assert.Equal(before, await CountsAsync());
    }

    private WebApplicationFactory<Program> CreateFactory(
        IChatClient aiClient, int maxInputLength = 2000, int timeoutSeconds = 10,
        ILoggerProvider? logProvider = null) =>
        _factory.WithWebHostBuilder(builder =>
        {
            if (logProvider is not null)
                builder.ConfigureLogging(logging => logging.AddProvider(logProvider));

            builder.ConfigureTestServices(services =>
            {
                services.RemoveAll<IChatClient>();
                services.AddSingleton<IChatClient>(aiClient);
                services.PostConfigure<AiOptions>(options =>
                {
                    options.MaxInputLength = maxInputLength;
                    options.TimeoutSeconds = timeoutSeconds;
                });
            });
        });

    private async Task<(int Proposals, int Jobs)> CountsAsync()
    {
        await using var db = _fixture.CreateDbContext();
        return (await db.AiProposals.CountAsync(), await db.Jobs.CountAsync());
    }

    private static Task<HttpResponseMessage> PostAsync(HttpClient client, string? text) =>
        client.PostAsJsonAsync(Url, new { Text = text });

    private static async Task<InterpretCommandResponse> ReadOkAsync(
        HttpResponseMessage response, CommandOutcome outcome)
    {
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var json = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(outcome.ToString(), json.GetProperty("outcome").GetString());
        var result = json.Deserialize<InterpretCommandResponse>(TestApiJson.Options);
        Assert.NotNull(result);
        Assert.Equal(outcome, result.Outcome);
        return result;
    }

    private static async Task AssertProblemAsync(HttpResponseMessage response, HttpStatusCode expected)
    {
        Assert.Equal(expected, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal((int)expected, problem.GetProperty("status").GetInt32());
    }

    private static FakeChatClient RespondWith(string json) =>
        new(_ => Task.FromResult(new ChatResponse(new ChatMessage(ChatRole.Assistant, json))
        {
            FinishReason = ChatFinishReason.Stop
        }));

    private sealed class FakeChatClient(Func<CancellationToken, Task<ChatResponse>> respond) : IChatClient
    {
        public int Calls { get; private set; }

        public Task<ChatResponse> GetResponseAsync(
            IEnumerable<ChatMessage> messages, ChatOptions? options = null,
            CancellationToken cancellationToken = default)
        {
            Calls++;
            return respond(cancellationToken);
        }

        public IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
            IEnumerable<ChatMessage> messages, ChatOptions? options = null,
            CancellationToken cancellationToken = default)
            => throw new NotSupportedException();

        public object? GetService(Type serviceType, object? serviceKey = null) => null;

        public void Dispose() { }
    }

    private sealed class AiWarningLogProvider : ILoggerProvider
    {
        public ConcurrentQueue<LogEntry> Entries { get; } = new();

        public ILogger CreateLogger(string categoryName) => new CapturingLogger(categoryName, Entries);

        public void Dispose() { }

        public sealed record LogEntry(string Message, Exception? Exception);

        private sealed class CapturingLogger(string category, ConcurrentQueue<LogEntry> entries) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

            public bool IsEnabled(LogLevel logLevel) =>
                category == "Makej.Api.AiCommands.InterpretCommand" && logLevel == LogLevel.Warning;

            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state,
                Exception? exception, Func<TState, Exception?, string> formatter)
            {
                if (IsEnabled(logLevel))
                    entries.Enqueue(new LogEntry(formatter(state, exception), exception));
            }
        }
    }

    private sealed class RateLimitedAnthropicHandler : HttpMessageHandler
    {
        public int Calls { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Calls++;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.TooManyRequests)
            {
                Content = new StringContent("""
                    {
                        "type": "error",
                        "error": {
                            "type": "rate_limit_error",
                            "message": "private-provider-details"
                        }
                    }
                    """, Encoding.UTF8, "application/json")
            });
        }
    }
}
