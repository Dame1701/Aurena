// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Abstractions;
using Aurena.Core.Models;
using RetroFormats.Plugin.Data.Models;

namespace RetroFormats.Plugin.Library;

internal sealed class RetroTrackCollection : TrackCollection, IAttributedCollection
{
    public override string SourcePluginName => "Retro";
    public RetroCollection? SourceCollection { get; init; }

    // The collection's canonical order, defined here (like Album/Playlist/Podcast) so playback, the
    // Remote Web and the in-app track list all read the same sequence rather than each ordering the
    // raw track list their own way.
    public override List<ITrack> OrderedTracks =>
        RetroTrackOrdering.Ordered(SourceCollection?.Tracks ?? []).Cast<ITrack>().ToList();

    // The composer/author, synthesised the same way the library/browse path does — so retro's now-playing
    // artist (and anything reading the frozen playing snapshot, e.g. scrobbling) matches the browse view
    // instead of being blank. Empty only when there is no source collection to name.
    public string Artist => SourceCollection is { } c
        ? RetroCollectionNaming.ArtistName(c.CustomArtist, c.CustomName, c.Name)
        : string.Empty;
}