// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using Avalonia.Media.Imaging;

namespace Jukebox.Plugin.Jukebox;

internal sealed class JukeboxQueueItemViewModel(JukeboxEntry entry, Bitmap? artwork)
{

    public JukeboxEntry Entry { get; } = entry;
    public Bitmap? Artwork { get; } = artwork;
}