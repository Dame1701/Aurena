// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Avalonia.Media.Imaging;

namespace Jukebox.Plugin.Jukebox;

internal sealed class JukeboxQueueItemViewModel(JukeboxEntry entry, Bitmap? artwork)
{

    public JukeboxEntry Entry { get; } = entry;
    public Bitmap? Artwork { get; } = artwork;
}