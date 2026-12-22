// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using ReactiveUI;

namespace Albums.Plugin.Tracks;

internal class DiscGroupHeaderViewModel(int discNumber) : ReactiveObject
{
    public string Label { get; } = $"Disc {discNumber}";
}