// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Podcast.Plugin.Shared;

// The on-disk layout convention for a feed's downloaded episodes, in one place: a feed's files live under
// "Podcasts/{feedId}" inside its media pool. Shared by the download service (which resolves it to create/find
// the folder) and the relocation workflow's descriptor/nodes (which map the old folder to the new), so the
// convention is defined once rather than re-spelled at each site.
internal static class PodcastPaths
{
    public static string FeedDirRelative(Guid feedId)
        => Path.Combine("Podcasts", feedId.ToString());
}