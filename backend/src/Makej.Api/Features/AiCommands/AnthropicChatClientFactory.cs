using Anthropic;
using Anthropic.Core;
using Anthropic.Models.Messages;
using Microsoft.Extensions.AI;

namespace Makej.Api.Features.AiCommands;

public static class AnthropicChatClientFactory
{
    public static IChatClient Create(AiOptions options, string? apiKey, HttpClient? httpClient = null)
    {
        if (options.Provider != "Anthropic")
            throw new InvalidOperationException("Provider must be Anhtropic");
        if (string.IsNullOrWhiteSpace(options.Model) || string.IsNullOrWhiteSpace(apiKey))
            throw new InvalidOperationException("Model or ApiKey cant be empty");
        if (options.MaxInputLength <= 0 || options.MaxOutputTokens <= 0 || options.TimeoutSeconds <= 0)
            throw new InvalidOperationException("All integer values must be greater than zero");

        var clientOptions = new ClientOptions
        {
            ApiKey = apiKey,
            MaxRetries = 0,
            Timeout = TimeSpan.FromSeconds(options.TimeoutSeconds)
        };

        if (httpClient is not null)
            clientOptions.HttpClient = httpClient;

        var client = new AnthropicClient(clientOptions);

        return client.AsIChatClient(options.Model)
            .AsBuilder()
            .ConfigureOptions(chatOptions =>
            {
                chatOptions.RawRepresentationFactory = _ =>
                    new MessageCreateParams
                    {
                        Model = options.Model,
                        MaxTokens = chatOptions.MaxOutputTokens
                            ?? options.MaxOutputTokens,
                        Messages = [],
                        Thinking = new ThinkingConfigDisabled(),
                        OutputConfig = new OutputConfig
                        {
                            Effort = Effort.Low
                        }
                    };
            })
            .Build();
    }
}
