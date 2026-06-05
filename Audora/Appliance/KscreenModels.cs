// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace Audora.Appliance;

// DTOs for `kscreen-doctor -j` output (KWin output/mode enumeration).
internal sealed record KscreenReport
{
    [JsonPropertyName("outputs")] public IReadOnlyList<KscreenOutput>? Outputs { get; init; }
}

internal sealed record KscreenOutput
{
    [JsonPropertyName("name")] public string? Name { get; init; }
    [JsonPropertyName("connected")] public bool Connected { get; init; }
    [JsonPropertyName("enabled")] public bool Enabled { get; init; }
    [JsonPropertyName("priority")] public int Priority { get; init; }
    [JsonPropertyName("currentModeId")] public string? CurrentModeId { get; init; }
    [JsonPropertyName("preferredModes")] public IReadOnlyList<string>? PreferredModes { get; init; }
    [JsonPropertyName("modes")] public IReadOnlyList<KscreenMode>? Modes { get; init; }
}

internal sealed record KscreenMode
{
    [JsonPropertyName("id")] public string? Id { get; init; }
    [JsonPropertyName("refreshRate")] public double RefreshRate { get; init; }
    [JsonPropertyName("size")] public KscreenSize? Size { get; init; }
}

internal sealed record KscreenSize
{
    [JsonPropertyName("width")] public int Width { get; init; }
    [JsonPropertyName("height")] public int Height { get; init; }
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(KscreenReport))]
internal partial class KscreenJsonContext : JsonSerializerContext;
