// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Collections.Generic;

namespace Aurena.Appliance;

// Fixed resolution tiers the kiosk exposes. Native = the display's preferred mode (always
// available); the rest map to a target pixel size and are offered only if the screen lists it.
internal enum ResolutionTier
{
    Native,
    UltraHd4K,
    QuadHd2K,
    FullHd1080,
    Hd720
}

internal sealed record DisplayResolutionState(ResolutionTier? Current, IReadOnlySet<ResolutionTier> Supported);

// Outcome of applying a tier. RestartRequired means the change enlarges the framebuffer, which the
// Pi's KMS driver rejects at runtime — the caller must restart the kiosk session so the new mode is
// established from native (see KscreenDisplayService.Apply).
internal enum ApplyResult
{
    AppliedLive,
    RestartRequired,
    Failed
}

internal interface IDisplayService
{
    DisplayResolutionState GetState();
    ApplyResult Apply(ResolutionTier tier);

    // Persists a tier that Apply reported as RestartRequired, so the post-restart ApplyPersisted
    // applies it. Called only once the user confirms the restart.
    void PrepareRestart(ResolutionTier tier);

    void ApplyPersisted();
}