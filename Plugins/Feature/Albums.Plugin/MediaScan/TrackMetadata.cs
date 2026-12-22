// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Albums.Plugin.Metadata;

namespace Albums.Plugin.MediaScan;

// What the scan settles on for one track once its embedded tags and its sidecar have both been consulted.
// Null Name means "leave the track's own default name".
internal sealed record TrackFacts(
    string? Name,
    int Index,
    int DiscNumber,
    TimeSpan Duration,
    string? MbRecordingId);

// The scan's per-track precedence rules, kept pure so they can be tested without a file or a database: the
// track sidecar is the authoritative store for recording-level metadata, and the tags only seed it.
internal static class TrackMetadata
{
    // The title a file is known by when its tags give none: its file name.
    public static string TitleOf(EmbeddedTags tags, string filePath)
        => tags.Title.Length > 0 ? tags.Title : Path.GetFileNameWithoutExtension(filePath);

    // A file with nothing but a name carries no tags worth freezing into a sidecar.
    public static bool HasAnyTag(EmbeddedTags tags, string filePath)
        => TitleOf(tags, filePath).Length > 0
           || tags.Album.Length > 0
           || tags.Artist.Length > 0
           || tags.TrackNumber > 0
           || tags.Year > 0;

    // The sidecar a track gets the first time it is scanned: its tags, track-level fields only.
    public static TrackSidecar BaselineSidecar(EmbeddedTags tags, string filePath)
        => new()
        {
            Title = TitleOf(tags, filePath),
            TrackNumber = tags.TrackNumber,
            DiscNumber = tags.DiscNumber > 0 ? tags.DiscNumber : 1,
            MbRecordingId = tags.MbRecordingId,
            Genres = [.. tags.Genres]
        };

    // The sidecar wins field by field wherever it has a value; the tags (null when they could not be read)
    // fill the rest. Without a sidecar, a tag title still names the track.
    public static TrackFacts Merge(EmbeddedTags? tags, string filePath, TrackSidecar? sidecar)
    {
        var name = sidecar is null && tags is not null ? TitleOf(tags, filePath) : null;
        var index = (int)(tags?.TrackNumber ?? 0);
        var discNumber = (int)(tags?.DiscNumber ?? 0);
        var recordingId = tags is { MbRecordingId.Length: > 0 } ? tags.MbRecordingId : null;

        if (sidecar is not null)
        {
            if (!string.IsNullOrEmpty(sidecar.MbRecordingId))
            {
                recordingId = sidecar.MbRecordingId;
            }

            if (!string.IsNullOrEmpty(sidecar.Title))
            {
                name = sidecar.Title;
            }

            if (sidecar.TrackNumber > 0)
            {
                index = (int)sidecar.TrackNumber;
            }

            if (sidecar.DiscNumber > 0)
            {
                discNumber = (int)sidecar.DiscNumber;
            }
        }

        return new TrackFacts(name is { Length: > 0 } ? name : null, index, discNumber,
            tags?.Duration ?? TimeSpan.Zero, recordingId);
    }
}
