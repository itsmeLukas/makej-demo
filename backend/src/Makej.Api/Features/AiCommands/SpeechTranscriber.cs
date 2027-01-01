using System.Net.Http.Headers;
using Microsoft.Extensions.Options;

namespace Makej.Api.Features.AiCommands;

public sealed class SpeechTranscriber(
    HttpClient httpClient,
    IOptions<SpeechTranscriberOptions> options)
{
    // Returns null when the provider response does not contain a transcript.
    public async Task<string?> TranscribeAsync(
        Stream audio,
        string audioFormat,
        CancellationToken cancellationToken)
    {
        // Disposing the form also disposes its parts, including the audio stream.
        using var form = new MultipartFormDataContent();

        var audioContent = new StreamContent(audio);
        audioContent.Headers.ContentType = new MediaTypeHeaderValue($"audio/{audioFormat}");

        form.Add(audioContent, "file", $"audio.{audioFormat}");
        form.Add(new StringContent(options.Value.Model), "model");
        form.Add(new StringContent("cs"), "languages[]");
        form.Add(new StringContent("json"), "response_format");

        using var response = await httpClient.PostAsync("audio/transcriptions", form, cancellationToken);
        response.EnsureSuccessStatusCode();

        var transcription = await response.Content
            .ReadFromJsonAsync<TranscriptionResult>(cancellationToken);

        return transcription?.Text;
    }

    private sealed record TranscriptionResult(string? Text);
}
