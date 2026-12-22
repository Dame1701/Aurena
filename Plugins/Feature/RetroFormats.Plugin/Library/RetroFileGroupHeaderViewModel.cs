// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using ReactiveUI;

namespace RetroFormats.Plugin.Library;

internal sealed class RetroFileGroupHeaderViewModel(string label) : ReactiveObject
{
    public string Label { get; } = label;
}