// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Aurena.Core;

// Runtime environment flags resolved once at startup and registered by the host. Shared so plugins can
// adapt to how Aurena was launched without re-parsing args/env.
//
// IsKiosk   — true when running as the Pi appliance (--kiosk / AURENA_KIOSK=1); the only context where
//             the kiosk system controls overlay is shown.
// IsTestMode — true when launched with --testmode / AURENA_TESTMODE=1; swaps hardware-backed appliance
//             services (Wi-Fi, audio, Bluetooth) for in-memory fakes so the controls can be exercised
//             on a dev box without the underlying hardware.
public sealed class AppEnvironment(bool isKiosk, bool isTestMode)
{
    public bool IsKiosk { get; } = isKiosk;

    public bool IsTestMode { get; } = isTestMode;
}