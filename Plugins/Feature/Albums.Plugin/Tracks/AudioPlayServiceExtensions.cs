// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core;
using Aurena.Core.Models;

namespace Albums.Plugin.Tracks;

internal static class AudioPlayServiceExtensions
{
    // Files are about to be renamed or moved under the album, so stop it if it is the one playing.
    internal static void StopIfPlaying(this IAudioPlayService audioPlayService, TrackCollection collection)
    {
        if (audioPlayService.PlayingTrackCollection?.CollectionId == collection.CollectionId)
        {
            audioPlayService.Stop();
        }
    }
}
