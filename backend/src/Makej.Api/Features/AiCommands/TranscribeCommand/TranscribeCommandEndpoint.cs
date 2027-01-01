using System.Diagnostics;
using System.Text.Json;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Mvc;

namespace Makej.Api.Features.AiCommands.TranscribeCommand;

public static class TranscribeCommandEndpoint
{
    // Known limitation: only the size is limited, not the exact audio duration.
    // Must be resolved before a production deployment.
    private const int MinAudioBytes = 1024;
    private const int MaxAudioBytes = 2 * 1024 * 1024;

    // The whole multipart request also contains boundaries and part headers.
    private const int MaxRequestBytes = MaxAudioBytes + 64 * 1024;

    public static void MapTranscribeCommandEndpoint(this IEndpointRouteBuilder app)
    {
        app.MapPost("/api/ai/commands/transcribe",
        async Task<Results<Ok<TranscribeCommandResponse>, BadRequest, ProblemHttpResult>> (
            IFormFile audio,
            SpeechTranscriber speechTranscriber,
            HttpContext httpContext,
            ILoggerFactory loggerFactory,
            CancellationToken ct
        ) =>
        {
            if (audio.Length < MinAudioBytes)
                return TypedResults.BadRequest();

            if (audio.Length > MaxAudioBytes)
                return TypedResults.Problem(statusCode: StatusCodes.Status413PayloadTooLarge);

            await using var audioStream = audio.OpenReadStream();

            var audioFormat = await DetectAudioFormatAsync(audioStream, ct);
            if (audioFormat is null)
                return TypedResults.Problem(statusCode: StatusCodes.Status415UnsupportedMediaType);

            var logger = loggerFactory.CreateLogger("Makej.Api.AiCommands.TranscribeCommand");
            var traceId = Activity.Current?.Id ?? httpContext.TraceIdentifier;

            string? text;
            try
            {
                text = await speechTranscriber.TranscribeAsync(audioStream, audioFormat, ct);
            }
            // HttpClient reports its own timeout as a cancellation. When the client
            // aborts the request instead, ct is cancelled and the exception propagates.
            catch (OperationCanceledException ex) when (!ct.IsCancellationRequested)
            {
                logger.LogWarning(
                    "Speech-to-text provider timed out. TraceId: {TraceId}, exception type: {ExceptionType}.",
                    traceId, ex.GetType().Name);
                return TypedResults.Problem(statusCode: StatusCodes.Status504GatewayTimeout);
            }
            catch (HttpRequestException ex)
            {
                logger.LogWarning(
                    "Speech-to-text request failed. TraceId: {TraceId}, provider status: {ProviderStatus}.",
                    traceId, (int?)ex.StatusCode);
                return TypedResults.Problem(statusCode: StatusCodes.Status502BadGateway);
            }
            catch (JsonException)
            {
                logger.LogWarning(
                    "Speech-to-text provider returned invalid JSON. TraceId: {TraceId}.",
                    traceId);
                return TypedResults.Problem(statusCode: StatusCodes.Status502BadGateway);
            }

            if (text is null)
            {
                logger.LogWarning(
                    "Speech-to-text provider returned no transcript. TraceId: {TraceId}.",
                    traceId);
                return TypedResults.Problem(statusCode: StatusCodes.Status502BadGateway);
            }

            // The provider worked, but the recording contains no recognizable speech.
            if (string.IsNullOrWhiteSpace(text))
                return TypedResults.Problem(statusCode: StatusCodes.Status422UnprocessableEntity);

            return TypedResults.Ok(new TranscribeCommandResponse(text.Trim()));
        })
        .RequireAuthorization()
        .RequireRateLimiting("ai-commands")
        .WithMetadata(new RequestSizeLimitAttribute(MaxRequestBytes))
        // Keep the audio in memory; larger uploads are otherwise buffered in a temporary file.
        .WithFormOptions(memoryBufferThreshold: MaxRequestBytes);
    }

    // The file name and content type come from the client, so only the content is trusted.
    private static async Task<string?> DetectAudioFormatAsync(Stream audio, CancellationToken ct)
    {
        var header = new byte[8];
        await audio.ReadExactlyAsync(header, ct);
        audio.Position = 0;

        // WebM files start with the EBML signature.
        if (header.AsSpan().StartsWith<byte>([0x1A, 0x45, 0xDF, 0xA3]))
            return "webm";

        // MP4 files start with the box size (4 bytes) followed by "ftyp".
        if (header.AsSpan(4).SequenceEqual("ftyp"u8))
            return "mp4";

        return null;
    }
}
