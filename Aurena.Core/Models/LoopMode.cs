// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Aurena.Core.Models;

// The loop axis of playback, orthogonal to the shuffle (order) axis: how playback behaves when it reaches the
// end of what it is playing. Off plays the set through once and stops; All loops the whole set; One repeats the
// current track. Cycled Off -> All -> One by the transport's repeat button.
public enum LoopMode
{
    Off = 0,
    All = 1,
    One = 2
}