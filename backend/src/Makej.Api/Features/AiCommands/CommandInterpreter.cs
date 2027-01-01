using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Options;

namespace Makej.Api.Features.AiCommands;

public sealed class CommandInterpreter(
    IChatClient chatClient,
    IOptions<AiOptions> options)
{
    private static readonly JsonSerializerOptions _serializerOptions = new()
    {
        TypeInfoResolver = new DefaultJsonTypeInfoResolver(),
        Converters =
        {
            new JsonStringEnumConverter(allowIntegerValues: false)
        }
    };

    public async Task<CommandResult?> InterpretAsync(string text, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(text) || text.Length > options.Value.MaxInputLength)
            return null;

        using var timeoutCts = CancellationTokenSource
            .CreateLinkedTokenSource(cancellationToken);

        timeoutCts.CancelAfter(
            TimeSpan.FromSeconds(options.Value.TimeoutSeconds));

        ChatMessage[] messages =
        [
            new(ChatRole.System, CommandPrompt.SystemPrompt),
            new(ChatRole.User, text)
        ];

        var chatOptions = new ChatOptions
        {
            MaxOutputTokens = options.Value.MaxOutputTokens
        };

        ChatResponse<CommandResult> response;
        try
        {
            response = await chatClient.GetResponseAsync<CommandResult>(
                messages,
                _serializerOptions,
                chatOptions,
                useJsonSchemaResponseFormat: true,
                cancellationToken: timeoutCts.Token
            );
        }
        catch (OperationCanceledException ex)
            when (!cancellationToken.IsCancellationRequested && timeoutCts.IsCancellationRequested)
        {
            throw new TimeoutException("AI request timed out.", ex);
        }

        if (response.FinishReason != ChatFinishReason.Stop)
            return null;

        return response.TryGetResult(out var result)
            ? result
            : null;
    }
}