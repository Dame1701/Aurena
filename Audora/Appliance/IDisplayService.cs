// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Collections.Generic;

namespace Audora.Appliance;

// Fixed resolution tiers the kiosk exposes. Native = the display's preferred mode (always
// available); the rest map to a target pixel size and are offered only if the screen lists it.
public enum ResolutionTier
{
    Native,
    UltraHd4K,
    QuadHd2K,
    FullHd1080,
    Hd720
}

public sealed record DisplayResolutionState(ResolutionTier? Current, IReadOnlySet<ResolutionTier> Supported);

public interface IDisplayService
{
    DisplayResolutionState GetState();
    void Apply(ResolutionTier tier);
    void ApplyPersisted();
}
