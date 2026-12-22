// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Kiosk.Plugin;

// In-memory stand-in for KscreenDisplayService used under --testmode, so the resolution panel can be
// exercised on a dev box with no kscreen-doctor. Models a 4K screen that lists every tier; applying a
// tier just remembers it, so the demo flow (pick a resolution, see it reflected) stays coherent.
internal sealed class FakeDisplayService : IDisplayService
{
    private static readonly IReadOnlySet<ResolutionTier> AllTiers = new HashSet<ResolutionTier>
    {
        ResolutionTier.Native,
        ResolutionTier.UltraHd4K,
        ResolutionTier.QuadHd2K,
        ResolutionTier.FullHd1080,
        ResolutionTier.Hd720
    };

    private ResolutionTier _current = ResolutionTier.Native;

    public DisplayResolutionState GetState() => new(_current, AllTiers);

    public ApplyResult Apply(ResolutionTier tier)
    {
        _current = tier;
        return ApplyResult.AppliedLive;
    }

    public void PrepareRestart(ResolutionTier tier) => _current = tier;

    public void ApplyPersisted()
    {
    }
}