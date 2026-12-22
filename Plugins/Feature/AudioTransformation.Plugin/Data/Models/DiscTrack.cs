// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace AudioTransformation.Plugin.Data.Models;

internal class DiscTrack
{
    public int Number { get; init; }
    public int DiscNumber { get; set; } = 1;
    public string Title { get; set; } = string.Empty;
    public string Artist { get; set; } = string.Empty;
    public string AlbumArtist { get; set; } = string.Empty;
    public TimeSpan Duration { get; init; }
    public int LbaOffset { get; init; } // Raw LBA from ioctl
}