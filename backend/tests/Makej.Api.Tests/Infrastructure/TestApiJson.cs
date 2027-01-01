using System.Text.Json;
using System.Text.Json.Serialization;

namespace Makej.Api.Tests.Infrastructure;

internal static class TestApiJson
{
    // Independent client-side configuration for typed API responses.
    internal static JsonSerializerOptions Options { get; } = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter(allowIntegerValues: false) }
    };
}
