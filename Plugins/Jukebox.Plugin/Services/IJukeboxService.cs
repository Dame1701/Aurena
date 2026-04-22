// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Core.Jukebox;

namespace Jukebox.Plugin.Services;

public interface IJukeboxService
{
    bool IsActive { get; }
    JukeboxEntry? NowPlaying { get; }
    IReadOnlyList<JukeboxEntry> Queue { get; }

    Task<AddTrackResult> AddTrackAsync(
        string userId, string username,
        Guid collectionId, int trackIndex,
        string trackTitle, string? artist, string? collectionName, double? durationSeconds);

    bool RemoveEntry(Guid entryId, string userId);

    JukeboxUserStatus GetUserStatus(string userId);

    JukeboxState GetState();

    void Activate();

    void Deactivate();

    void TakeOver();
}

public record JukeboxUserStatus(
    int QueuedCount,
    bool InCooldown,
    int? CooldownRemainingSeconds,
    int? NextPosition);

public record AddTrackResult(bool Success, string? Message, JukeboxEntry? Entry, int? CooldownRemainingSeconds = null);
