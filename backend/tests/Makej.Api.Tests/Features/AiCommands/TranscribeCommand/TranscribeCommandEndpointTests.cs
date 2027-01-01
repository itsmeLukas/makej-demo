using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Makej.Api.Features.AiCommands;
using Makej.Api.Tests.Infrastructure;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http.Metadata;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Makej.Api.Tests.Features.AiCommands.TranscribeCommand;

public sealed class TranscribeCommandEndpointTests : IClassFixture<PostgreSqlFixture>, IDisposable
{
    private const string Url = "/api/ai/commands/transcribe";
    private const string Transcript = "Založ zakázku Rekonstrukce koupelny.";
    private const string FakeApiKey = "fake-test-key";
    private const int MinAudioBytes = 1024;
    private const int MaxAudioBytes = 2 * 1024 * 1024;

    private readonly PostgreSqlFixture _fixture;
    private readonly MakejWebApplicationFactory _factory;

    public TranscribeCommandEndpointTests(PostgreSqlFixture fixture)
    {
        _fixture = fixture;
        _factory = new MakejWebApplicationFactory(fixture.ConnectionString);
    }

    public void Dispose() => _factory.Dispose();

    [Theory]
    [InlineData("webm", MinAudioBytes)]
    [InlineData("mp4", MaxAudioBytes)]
    public async Task Transcribe_WithValidAudio_ReturnsTranscriptWithoutWrites(string format, int size)
    {
        using var openAi = RespondWith(JsonSerializer.Serialize(new { text = $"  {Transcript}\n" }));
        using var factory = CreateFactory(openAi);
        using var client = await TestAuthentication.CreateAuthenticatedClientAsync(factory);
        var before = await CountsAsync();
        var audio = CreateAudio(format, size);

        // The declared name and type are misleading on purpose; the server must ignore them.
        using var response = await PostAsync(client, audio, "../../private-name.exe", "text/plain");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var json = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(Transcript, json.GetProperty("text").GetString());
        Assert.Equal(before, await CountsAsync());

        Assert.Equal(1, openAi.Calls);
        Assert.Equal("https://api.openai.com/v1/audio/transcriptions", openAi.Url);
        // Assert.True keeps a wrongly used real key out of the test output.
        Assert.True(openAi.Authorization == $"Bearer {FakeApiKey}", "Unexpected OpenAI API key.");
        Assert.Equal(["file", "languages[]", "model", "response_format"], openAi.Parts.Keys.Order());
        Assert.Equal("gpt-transcribe", openAi.Parts["model"].Text);
        Assert.Equal("cs", openAi.Parts["languages[]"].Text);
        Assert.Equal("json", openAi.Parts["response_format"].Text);
        var file = openAi.Parts["file"];
        Assert.Equal($"audio.{format}", file.FileName);
        Assert.Equal($"audio/{format}", file.ContentType);
        Assert.True(audio.AsSpan().SequenceEqual(file.Content), "The audio was not forwarded unchanged.");
    }

    [Theory]
    [InlineData(0, HttpStatusCode.BadRequest)]
    [InlineData(MinAudioBytes - 1, HttpStatusCode.BadRequest)]
    [InlineData(MaxAudioBytes + 1, HttpStatusCode.RequestEntityTooLarge)]
    public async Task Transcribe_WithInvalidAudioSize_IsRejectedWithoutCallingOpenAi(
        int size, HttpStatusCode expected)
    {
        using var openAi = RespondWithTranscript();
        using var factory = CreateFactory(openAi);
        using var client = await TestAuthentication.CreateAuthenticatedClientAsync(factory);

        using var response = await PostAsync(client, CreateAudio("webm", size));

        await AssertProblemAsync(response, expected);
        Assert.Equal(0, openAi.Calls);
    }

    [Fact]
    public async Task Transcribe_WithoutAudioFile_ReturnsBadRequestWithoutCallingOpenAi()
    {
        using var openAi = RespondWithTranscript();
        using var factory = CreateFactory(openAi);
        using var client = await TestAuthentication.CreateAuthenticatedClientAsync(factory);
        using var form = new MultipartFormDataContent { { new StringContent("x"), "other" } };

        using var response = await client.PostAsync(Url, form);

        await AssertProblemAsync(response, HttpStatusCode.BadRequest);
        Assert.Equal(0, openAi.Calls);
    }

    [Fact]
    public async Task Transcribe_WhenContentIsNotSupportedAudio_ReturnsUnsupportedMediaTypeWithoutCallingOpenAi()
    {
        using var openAi = RespondWithTranscript();
        using var factory = CreateFactory(openAi);
        using var client = await TestAuthentication.CreateAuthenticatedClientAsync(factory);

        // Only the declared name and type claim to be WebM.
        using var response = await PostAsync(client, new byte[MinAudioBytes], "audio.webm", "audio/webm");

        await AssertProblemAsync(response, HttpStatusCode.UnsupportedMediaType);
        Assert.Equal(0, openAi.Calls);
    }

    [Fact]
    public void Transcribe_WhenMapped_LimitsWholeRequestSize()
    {
        // TestServer does not enforce this limit, Kestrel does. The test guards the configuration.
        using var client = TestAuthentication.CreateClient(_factory);

        var endpoint = Assert.Single(_factory.Services.GetRequiredService<EndpointDataSource>()
            .Endpoints
            .OfType<RouteEndpoint>(), endpoint => endpoint.RoutePattern.RawText == Url);

        var limit = endpoint.Metadata.GetMetadata<IRequestSizeLimitMetadata>();
        Assert.NotNull(limit);
        Assert.Equal(MaxAudioBytes + 64 * 1024, limit.MaxRequestBodySize);
    }

    [Fact]
    public async Task Transcribe_WhenAnonymous_ReturnsUnauthorizedWithoutCallingOpenAi()
    {
        using var openAi = RespondWithTranscript();
        using var factory = CreateFactory(openAi);
        using var client = TestAuthentication.CreateClient(factory);
        await TestAuthentication.RefreshCsrfTokenAsync(client);

        using var response = await PostAsync(client, CreateAudio());

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal(0, openAi.Calls);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Transcribe_WithoutValidCsrf_ReturnsBadRequestWithoutCallingOpenAi(bool invalidToken)
    {
        using var openAi = RespondWithTranscript();
        using var factory = CreateFactory(openAi);
        using var client = await TestAuthentication.CreateAuthenticatedClientAsync(factory);
        client.DefaultRequestHeaders.Remove(TestAuthentication.CsrfHeader);
        if (invalidToken)
            client.DefaultRequestHeaders.Add(TestAuthentication.CsrfHeader, "invalid-token");

        using var response = await PostAsync(client, CreateAudio());

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(0, openAi.Calls);
    }

    [Fact]
    public async Task Transcribe_WhenRateLimitExceeded_RejectsTranscribeAndInterpret()
    {
        using var openAi = RespondWithTranscript();
        using var factory = CreateFactory(openAi);
        using var client = await TestAuthentication.CreateAuthenticatedClientAsync(factory);

        for (var i = 0; i < 10; i++)
        {
            using var allowed = await PostAsync(client, CreateAudio());
            Assert.Equal(HttpStatusCode.OK, allowed.StatusCode);
        }

        using var rejected = await PostAsync(client, CreateAudio());
        // Both paid AI endpoints share one limit.
        using var rejectedInterpret = await client.PostAsJsonAsync(
            "/api/ai/commands/interpret", new { Text = Transcript });

        Assert.Equal(HttpStatusCode.TooManyRequests, rejected.StatusCode);
        Assert.Equal(HttpStatusCode.TooManyRequests, rejectedInterpret.StatusCode);
        Assert.Equal(10, openAi.Calls);
    }

    [Fact]
    public async Task Transcribe_WhenOpenAiRejectsRequest_ReturnsSafeBadGatewayWithoutRetry()
    {
        using var openAi = RespondWith(
            """{"error":{"message":"private-provider-details"}}""", HttpStatusCode.TooManyRequests);
        var logs = new CapturingLogProvider();
        using var factory = CreateFactory(openAi, logProvider: logs);
        using var client = await TestAuthentication.CreateAuthenticatedClientAsync(factory);

        using var response = await PostAsync(client, CreateAudio());

        await AssertProblemAsync(response, HttpStatusCode.BadGateway);
        Assert.DoesNotContain("private-provider-details", await response.Content.ReadAsStringAsync());
        Assert.Equal(1, openAi.Calls);
        Assert.Contains(logs.Messages, message => message.Contains("provider status: 429"));
        Assert.DoesNotContain(logs.Messages, message => message.Contains("private-provider-details"));
        Assert.DoesNotContain(logs.Messages, message => message.Contains(FakeApiKey));
    }

    [Theory]
    [InlineData("not JSON private-transcript")]
    [InlineData("""{"text":["private-transcript"]}""")]
    [InlineData("""{"other":"private-transcript"}""")]
    [InlineData("null")]
    public async Task Transcribe_WithInvalidOpenAiResponse_ReturnsSafeBadGateway(string body)
    {
        using var openAi = RespondWith(body);
        var logs = new CapturingLogProvider();
        using var factory = CreateFactory(openAi, logProvider: logs);
        using var client = await TestAuthentication.CreateAuthenticatedClientAsync(factory);

        using var response = await PostAsync(client, CreateAudio());

        await AssertProblemAsync(response, HttpStatusCode.BadGateway);
        Assert.Equal(1, openAi.Calls);
        Assert.DoesNotContain(logs.Messages, message => message.Contains("private-transcript"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task Transcribe_WhenNoSpeechIsRecognized_ReturnsUnprocessableEntity(string text)
    {
        using var openAi = RespondWith(JsonSerializer.Serialize(new { text }));
        using var factory = CreateFactory(openAi);
        using var client = await TestAuthentication.CreateAuthenticatedClientAsync(factory);

        using var response = await PostAsync(client, CreateAudio());

        await AssertProblemAsync(response, HttpStatusCode.UnprocessableEntity);
    }

    [Fact]
    public async Task Transcribe_WhenOpenAiDoesNotRespondInTime_ReturnsGatewayTimeout()
    {
        using var openAi = new FakeOpenAiHandler(WaitForCancellationAsync);
        using var factory = CreateFactory(openAi, timeoutSeconds: 1);
        using var client = await TestAuthentication.CreateAuthenticatedClientAsync(factory);

        using var response = await PostAsync(client, CreateAudio()).WaitAsync(TimeSpan.FromSeconds(10));

        await AssertProblemAsync(response, HttpStatusCode.GatewayTimeout);
        Assert.Equal(1, openAi.Calls);
    }

    [Fact]
    public async Task Transcribe_WhenClientCancelsRequest_CancelsOpenAiCallWithoutReportingTimeout()
    {
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var cancelled = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var openAi = new FakeOpenAiHandler(async token =>
        {
            using var registration = token.Register(() => cancelled.TrySetResult());
            started.TrySetResult();
            return await WaitForCancellationAsync(token);
        });
        var logs = new CapturingLogProvider();
        using var factory = CreateFactory(openAi, logProvider: logs);
        using var client = await TestAuthentication.CreateAuthenticatedClientAsync(factory);
        using var cts = new CancellationTokenSource();

        var request = PostAsync(client, CreateAudio(), cancellationToken: cts.Token);
        await started.Task.WaitAsync(TimeSpan.FromSeconds(10));
        await cts.CancelAsync();

        // Well before the 15 s provider timeout, so only the client could have caused it.
        await cancelled.Task.WaitAsync(TimeSpan.FromSeconds(5));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => request);
        Assert.DoesNotContain(logs.Messages, message => message.Contains("provider timed out"));
    }

    private WebApplicationFactory<Program> CreateFactory(
        FakeOpenAiHandler openAi, int timeoutSeconds = 15, ILoggerProvider? logProvider = null) =>
        _factory.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("OpenAI:ApiKey", FakeApiKey);

            if (logProvider is not null)
                builder.ConfigureLogging(logging => logging.AddProvider(logProvider));

            builder.ConfigureTestServices(services =>
            {
                // Replaces the network; no DNS, connection or paid call.
                services.AddHttpClient<SpeechTranscriber>()
                    .ConfigurePrimaryHttpMessageHandler(() => openAi);
                services.PostConfigure<SpeechTranscriberOptions>(options =>
                    options.TimeoutSeconds = timeoutSeconds);
            });
        });

    private async Task<(int Proposals, int Jobs)> CountsAsync()
    {
        await using var db = _fixture.CreateDbContext();
        return (await db.AiProposals.CountAsync(), await db.Jobs.CountAsync());
    }

    private static byte[] CreateAudio(string format = "webm", int size = MinAudioBytes)
    {
        byte[] signature = format == "webm"
            ? [0x1A, 0x45, 0xDF, 0xA3]
            : [0, 0, 0, 0x18, .. "ftyp"u8];
        var audio = new byte[size];
        signature.AsSpan(0, Math.Min(size, signature.Length)).CopyTo(audio);
        return audio;
    }

    private static async Task<HttpResponseMessage> PostAsync(
        HttpClient client, byte[] audio, string fileName = "audio.webm", string contentType = "audio/webm",
        CancellationToken cancellationToken = default)
    {
        using var form = new MultipartFormDataContent();
        var file = new ByteArrayContent(audio);
        file.Headers.ContentType = new MediaTypeHeaderValue(contentType);
        form.Add(file, "audio", fileName);
        return await client.PostAsync(Url, form, cancellationToken);
    }

    private static async Task AssertProblemAsync(HttpResponseMessage response, HttpStatusCode expected)
    {
        Assert.Equal(expected, response.StatusCode);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal((int)expected, problem.GetProperty("status").GetInt32());
    }

    private static FakeOpenAiHandler RespondWithTranscript() =>
        RespondWith(JsonSerializer.Serialize(new { text = Transcript }));

    private static FakeOpenAiHandler RespondWith(string body, HttpStatusCode statusCode = HttpStatusCode.OK) =>
        new(_ => Task.FromResult(new HttpResponseMessage(statusCode)
        {
            Content = new StringContent(body, Encoding.UTF8, "application/json")
        }));

    private static async Task<HttpResponseMessage> WaitForCancellationAsync(CancellationToken cancellationToken)
    {
        await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
        throw new InvalidOperationException("The delay should have been cancelled.");
    }

    private sealed record SentPart(string? FileName, string? ContentType, byte[] Content)
    {
        public string Text => Encoding.UTF8.GetString(Content);
    }

    private sealed class FakeOpenAiHandler(
        Func<CancellationToken, Task<HttpResponseMessage>> respond) : HttpMessageHandler
    {
        public int Calls { get; private set; }
        public string? Url { get; private set; }
        public string? Authorization { get; private set; }
        public Dictionary<string, SentPart> Parts { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Calls++;
            Url = request.RequestUri?.ToString();
            Authorization = request.Headers.Authorization?.ToString();
            await ReadPartsAsync(request.Content!, cancellationToken);
            return await respond(cancellationToken);
        }

        private async Task ReadPartsAsync(HttpContent content, CancellationToken cancellationToken)
        {
            Parts.Clear();
            var boundary = content.Headers.ContentType!.Parameters
                .Single(parameter => parameter.Name == "boundary").Value!.Trim('"');
            var reader = new MultipartReader(boundary, await content.ReadAsStreamAsync(cancellationToken));

            while (await reader.ReadNextSectionAsync(cancellationToken) is { } section)
            {
                var disposition = ContentDispositionHeaderValue.Parse(section.ContentDisposition!);
                using var buffer = new MemoryStream();
                await section.Body.CopyToAsync(buffer, cancellationToken);
                Parts.Add(disposition.Name!.Trim('"'),
                    new SentPart(disposition.FileName?.Trim('"'), section.ContentType, buffer.ToArray()));
            }
        }
    }

    private sealed class CapturingLogProvider : ILoggerProvider, ILogger
    {
        public ConcurrentQueue<string> Messages { get; } = new();

        public ILogger CreateLogger(string categoryName) => this;

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state,
            Exception? exception, Func<TState, Exception?, string> formatter) =>
            Messages.Enqueue($"{formatter(state, exception)} {exception}");

        public void Dispose() { }
    }
}
