// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

namespace Audora.Appliance;

// Runtime environment flags resolved once at startup. IsKiosk is true when Audora runs as the
// Pi appliance (launched with --kiosk or AUDORA_KIOSK=1) — the only context where the hidden
// system controls (power, display resolution) are shown.
public sealed class AppEnvironment(bool isKiosk)
{
    public bool IsKiosk { get; } = isKiosk;
}
