// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Jukebox.Plugin.Jukebox;

internal interface IJukeboxService
{
    Task<AddTrackResult> AddTrackAsync(
        string userId, string username,
        Guid collectionId, int trackIndex,
        string trackTitle, string? artist, string? collectionName, string? artworkPath, double? durationSeconds);

    bool RemoveEntry(Guid entryId, string userId);

    JukeboxUserStatus GetUserStatus(string userId);

    JukeboxState GetState();

    void Activate();

    void Deactivate();

    void TakeOver();

    void ClearQueue();
}

internal record JukeboxUserStatus(
    int QueuedCount,
    bool InCooldown,
    int? CooldownRemainingSeconds,
    int? NextPosition);

internal record AddTrackResult(
    bool Success,
    string? Message,
    JukeboxEntry? Entry,
    int? CooldownRemainingSeconds = null);