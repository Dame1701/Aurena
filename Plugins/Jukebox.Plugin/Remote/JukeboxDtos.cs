// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

namespace Jukebox.Plugin.Remote;

public record AuthRequest(string Name, string Email);

public record AuthResponse(string UserId, string Token, string Name);

public record AddTrackRequest(string CollectionId, string TrackId);

public record UserStatusResponse(
    int QueuedCount,
    bool InCooldown,
    int? CooldownRemainingSeconds,
    int? NextPosition);
