// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

namespace Jukebox.Plugin.Remote;

internal record AuthRequest(string Name, string? Email);

internal record AuthResponse(string UserId, string Token, string Name);

internal record AddTrackRequest(string CollectionId, string TrackId);

internal record UserStatusResponse(
    int QueuedCount,
    bool InCooldown,
    int? CooldownRemainingSeconds,
    int? NextPosition);