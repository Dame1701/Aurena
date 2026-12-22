// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.UI.Common;

namespace Albums.Plugin.Tools.MergeAlbum;

// The user-facing resolution of a completed merge attempt, decided from the two things the dialog worker
// records: the directory a successful merge returned, and any exception it threw. Extracted from
// MergeAlbumDialog so the failure-vs-cancel distinction is unit-testable in isolation — a merge that throws
// must surface an error dialog, while a genuine cancel (no directory, no exception) stays silent. The two
// once looked identical because a failure was swallowed, so this decision is the property worth guarding.
internal sealed record MergeResolution(string? NewDirectory, string? ErrorTitle, string? ErrorMessage)
{
    // True when the user must be shown an error dialog rather than the merge just closing silently.
    public bool ShouldShowError => ErrorMessage is not null;

    public static MergeResolution Resolve(string? result, Exception? failure)
        => failure is not null
            ? new MergeResolution(null, "Merge failed",
                $"The albums could not be merged.\n\n{FriendlyError.Describe(failure)}")
            : new MergeResolution(result, null, null);
}