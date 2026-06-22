using System.Text.Json;

namespace Aurena.Remote.Tests;

// The SSE payloads are serialized camelCase (the Angular client's convention), so tests deserialize
// case-insensitively — mirroring how the web client reads them.
internal static class RemoteJson
{
    public static readonly JsonSerializerOptions CaseInsensitive = new() { PropertyNameCaseInsensitive = true };

    public static T Deserialize<T>(string json)
    {
        return JsonSerializer.Deserialize<T>(json, CaseInsensitive)!;
    }
}
