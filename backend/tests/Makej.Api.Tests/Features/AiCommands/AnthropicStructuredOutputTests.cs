using System.Net;
using System.Text;
using System.Text.Json;
using Anthropic.Exceptions;
using Makej.Api.Features.AiCommands;
using Microsoft.Extensions.Options;

namespace Makej.Api.Tests.Features.AiCommands;

public sealed class AnthropicStructuredOutputTests
{
    [Fact]
    public async Task InterpretAsync_WithAnthropicAdapter_SendsNativeSchemaAndReturnsTypedResult()
    {
        var options = CreateOptions();

        // Use the production factory and intercept every HTTP request in memory.
        // The API key is fake; no real DNS, connection or paid model call.
        using var handler = new FakeAnthropicHandler();
        using var httpClient = new HttpClient(handler);
        using var chatClient = AnthropicChatClientFactory.Create(options, "fake-test-key", httpClient);

        var interpreter = new CommandInterpreter(chatClient, Options.Create(options));
        const string text = "Založ zakázku Koupelna.";

        var result = await interpreter.InterpretAsync(text, CancellationToken.None);

        Assert.NotNull(result);
        Assert.Equal(CommandOutcome.CreateJob, result.Outcome);
        Assert.Equal("Koupelna", result.Name);
        Assert.Null(result.Description);
        Assert.Equal(1, handler.Calls);
        Assert.NotNull(handler.Body);
        Assert.Equal("/v1/messages", handler.Path);
        using var request = JsonDocument.Parse(handler.Body);
        var root = request.RootElement;
        Assert.Equal(options.Model, root.GetProperty("model").GetString());
        Assert.Equal(options.MaxOutputTokens, root.GetProperty("max_tokens").GetInt32());
        Assert.Equal("disabled", root.GetProperty("thinking").GetProperty("type").GetString());

        var outputConfig = root.GetProperty("output_config");
        Assert.Equal("low", outputConfig.GetProperty("effort").GetString());
        var format = outputConfig.GetProperty("format");
        Assert.Equal("json_schema", format.GetProperty("type").GetString());
        var schema = format.GetProperty("schema");
        Assert.False(schema.GetProperty("additionalProperties").GetBoolean());
        var properties = schema.GetProperty("properties");
        var outcomes = properties.GetProperty("Outcome").GetProperty("enum").EnumerateArray()
            .Select(item => item.GetString()).ToArray();
        Assert.Equal(Enum.GetNames<CommandOutcome>(), outcomes);
        Assert.Contains(schema.GetProperty("required").EnumerateArray(),
            property => property.GetString() == "Outcome");

        Assert.Contains("Makej", root.GetProperty("system").GetRawText());
        var message = Assert.Single(root.GetProperty("messages").EnumerateArray().ToArray());
        Assert.Equal("user", message.GetProperty("role").GetString());
        var content = message.GetProperty("content");
        var userText = content.ValueKind == JsonValueKind.String
            ? content.GetString()
            : Assert.Single(content.EnumerateArray().ToArray()).GetProperty("text").GetString();
        Assert.Equal(text, userText);
        Assert.True(!root.TryGetProperty("tools", out var tools) || tools.GetArrayLength() == 0);
    }

    [Fact]
    public async Task InterpretAsync_WhenAnthropicReturnsRateLimit_PropagatesErrorWithoutRetry()
    {
        var options = CreateOptions();
        using var handler = new FakeAnthropicHandler(HttpStatusCode.TooManyRequests);
        using var httpClient = new HttpClient(handler);
        using var chatClient = AnthropicChatClientFactory.Create(options, "fake-test-key", httpClient);
        var interpreter = new CommandInterpreter(chatClient, Options.Create(options));

        await Assert.ThrowsAsync<AnthropicRateLimitException>(() =>
            interpreter.InterpretAsync("Založ zakázku Koupelna.", CancellationToken.None));

        Assert.Equal(1, handler.Calls);
    }

    private static AiOptions CreateOptions() => new()
    {
        Provider = "Anthropic",
        Model = "claude-haiku-5-5",
        MaxInputLength = 2000,
        MaxOutputTokens = 1024,
        TimeoutSeconds = 10
    };

    private sealed class FakeAnthropicHandler(HttpStatusCode statusCode = HttpStatusCode.OK) : HttpMessageHandler
    {
        public int Calls { get; private set; }
        public string? Body { get; private set; }
        public string? Path { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Calls++;
            Path = request.RequestUri?.AbsolutePath;
            Body = await request.Content!.ReadAsStringAsync(cancellationToken);

            if (statusCode == HttpStatusCode.TooManyRequests)
            {
                return new HttpResponseMessage(statusCode)
                {
                    Content = new StringContent("""
                        {
                            "type": "error",
                            "error": {
                                "type": "rate_limit_error",
                                "message": "Simulated rate limit."
                            }
                        }
                        """, Encoding.UTF8, "application/json")
                };
            }

            return new HttpResponseMessage(statusCode)
            {
                Content = new StringContent("""
                    {
                        "id": "msg_fake",
                        "type": "message",
                        "role": "assistant",
                        "model": "claude-haiku-5-5",
                        "content": [
                            {
                                "type": "text",
                                "text": "{\"Outcome\":\"CreateJob\",\"Name\":\"Koupelna\",\"Description\":null}"
                            }
                        ],
                        "stop_reason": "end_turn",
                        "stop_sequence": null,
                        "usage": { "input_tokens": 10, "output_tokens": 20 }
                    }
                    """, Encoding.UTF8, "application/json")
            };
        }
    }
}
