namespace Makej.Api.Features.AiCommands;

public sealed class AiOptions
{
    public string Provider { get; set; } = string.Empty;
    public string Model { get; set; } = string.Empty;
    public int TimeoutSeconds { get; set; }
    public int MaxOutputTokens { get; set; }
    public int MaxInputLength { get; set; }
}
