// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Playback;

namespace Aurena.OsIntegration;

// Nothing to hold awake — a platform whose power API isn't wired yet. IsSupported false is what lets the
// settings section say so instead of offering a switch that does nothing.
internal sealed class NullSleepInhibitor : ISleepInhibitor
{
    public bool IsSupported => false;

    public void Acquire()
    {
    }

    public void Release()
    {
    }
}
