// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace AudioTransformation.Plugin.Data.Models;

internal class Disc
{
    // The stand-ins a disc carries when the online lookup found nothing: the TOC alone has no names in it.
    // Named so the rip path can recognise them and warn rather than silently rip an unidentifiable album.
    public const string UnknownTitle = "Unknown Album";
    public const string UnknownArtist = "Unknown Artist";

    public string Title { get; set; } = UnknownTitle;
    public string Artist { get; set; } = UnknownArtist;
    public int Year { get; set; }
    public int DiscNumber { get; set; } = 1;
    public string MusicBrainzReleaseId { get; set; } = string.Empty;
    // The reason is logged where the lookup failed; the screen only needs to know that it did.
    public bool MetadataLookupFailed { get; set; }
    public List<DiscTrack> Tracks { get; init; } = [];
}