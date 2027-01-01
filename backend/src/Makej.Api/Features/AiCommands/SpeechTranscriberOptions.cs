namespace Makej.Api.Features.AiCommands;

public sealed class SpeechTranscriberOptions
{
    public string Model { get; set; } = string.Empty;
    public int TimeoutSeconds { get; set; }
}
