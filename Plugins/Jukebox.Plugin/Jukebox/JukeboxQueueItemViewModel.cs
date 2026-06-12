// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Core.Jukebox;
using Avalonia.Media.Imaging;

namespace Jukebox.Plugin.Jukebox;

internal sealed class JukeboxQueueItemViewModel
{
    public JukeboxQueueItemViewModel(JukeboxEntry entry, Bitmap? artwork)
    {
        Entry = entry;
        Artwork = artwork;
    }

    public JukeboxEntry Entry { get; }
    public Bitmap? Artwork { get; }
}