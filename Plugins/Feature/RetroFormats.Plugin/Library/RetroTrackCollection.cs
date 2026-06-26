// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Core.Abstractions;
using Aurena.Core.Models;
using RetroFormats.Plugin.Data.Models;

namespace RetroFormats.Plugin.Library;

internal sealed class RetroTrackCollection : TrackCollection
{
    public override string SourcePluginName => "Retro";
    public RetroCollection? SourceCollection { get; init; }

    // The collection's canonical order, defined here (like Album/Playlist/Podcast) so playback, the
    // Remote Web and the in-app track list all read the same sequence rather than each ordering the
    // raw track list their own way.
    public override List<ITrack> OrderedTracks =>
        RetroTrackOrdering.Ordered(SourceCollection?.Tracks ?? []).Cast<ITrack>().ToList();
}