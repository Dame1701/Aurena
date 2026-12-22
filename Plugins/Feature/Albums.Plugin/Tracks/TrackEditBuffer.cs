// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Albums.Plugin.Data.Models;
using ReactiveUI;

namespace Albums.Plugin.Tracks;

// What the edit boxes of one track row hold while the album is being edited. They hold text: a track or disc
// number is always 1..99, so a number typed outside that is clamped, and anything that is not a number is left
// as typed for the editor's own validation to flag. The track model is untouched until a save applies this.
internal sealed class TrackEditBuffer : ReactiveObject
{
    public TrackEditBuffer(AlbumTrack track) => Reset(track);

    public string Name
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    } = string.Empty;

    public string Index
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, Clamped(value));
    } = string.Empty;

    public string DiscNumber
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, Clamped(value));
    } = string.Empty;

    // Back to what the track model holds.
    public void Reset(AlbumTrack track)
    {
        Name = track.Name ?? string.Empty;
        Index = TrackEditFields.AsEditField(track.Index);
        DiscNumber = TrackEditFields.AsEditField(track.DiscNumber);
    }

    // Writes the buffer onto the track model; a number that is not one leaves the model's as it was.
    public void ApplyTo(AlbumTrack track)
    {
        track.Name = Name;
        track.Index = TrackEditFields.ParseNumber(Index, track.Index);
        track.DiscNumber = TrackEditFields.ParseNumber(DiscNumber, track.DiscNumber);
    }

    private static string Clamped(string text)
        => int.TryParse(text, out var number) ? TrackEditFields.AsEditField(number) : text;
}
