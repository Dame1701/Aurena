// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Text.Json.Serialization;

namespace Scrobbling.Plugin.Scrobbling;

// Wire DTOs for the ListenBrainz API (https://listenbrainz.readthedocs.io/en/latest/users/api/core.html).
// Public because they cross the remote API as serialized JSON; property names are snake_case to match the
// service, so each carries an explicit [JsonPropertyName]. Kept deliberately minimal — only the fields
// Aurena sends or reads.

/// <summary>Body of <c>POST /1/submit-listens</c>.</summary>
public sealed class SubmitListensRequest
{
    [JsonPropertyName("listen_type")]
    public required string ListenType { get; init; }

    [JsonPropertyName("payload")]
    public required IReadOnlyList<ListenPayload> Payload { get; init; }
}

public sealed class ListenPayload
{
    /// <summary>Unix seconds the track started. Omitted for a <c>playing_now</c> submission.</summary>
    [JsonPropertyName("listened_at")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public long? ListenedAt { get; init; }

    [JsonPropertyName("track_metadata")]
    public required TrackMetadata TrackMetadata { get; init; }
}

public sealed class TrackMetadata
{
    [JsonPropertyName("track_name")]
    public required string TrackName { get; init; }

    [JsonPropertyName("artist_name")]
    public required string ArtistName { get; init; }

    [JsonPropertyName("release_name")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? ReleaseName { get; init; }

    [JsonPropertyName("additional_info")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public AdditionalInfo? AdditionalInfo { get; init; }
}

public sealed class AdditionalInfo
{
    [JsonPropertyName("duration_ms")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public long? DurationMs { get; init; }

    [JsonPropertyName("media_player")]
    public string MediaPlayer { get; init; } = "Aurena";

    [JsonPropertyName("submission_client")]
    public string SubmissionClient { get; init; } = "Aurena";
}

/// <summary>Response of <c>GET /1/validate-token</c>.</summary>
public sealed class ValidateTokenResponse
{
    [JsonPropertyName("valid")]
    public bool Valid { get; init; }

    [JsonPropertyName("user_name")]
    public string? UserName { get; init; }
}