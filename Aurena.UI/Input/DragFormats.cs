// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Abstractions;
using Avalonia.Input;

namespace Aurena.UI.Input;

public static class DragFormats
{
    public static readonly DataFormat<ITrack> AlbumTrack = DataFormat.CreateInProcessFormat<ITrack>("AlbumTrack");
}