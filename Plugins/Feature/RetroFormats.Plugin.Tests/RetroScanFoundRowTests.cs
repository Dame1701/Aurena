// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.MediaLibrary;
using Aurena.Core.TypedIds;
using RetroFormats.Plugin.Scan;

namespace RetroFormats.Plugin.Tests;

// The scan found-list row a single module file contributes. Retro modules parse to several subsongs and
// live under a directory-backed collection, so the row must be keyed to the file — one row per module,
// named by the module and pointing at its own path — rather than one lumped row per collection (the old
// behaviour, which listed collections where the album scanner lists files).
public sealed class RetroScanFoundRowTests
{
    private static readonly MediaLibraryId Source = MediaLibraryIds.RetroMediaLibraryId;
    private static readonly MediaPoolId Pool = MediaPoolId.Generate();

    [Fact]
    public void NewFile_YieldsOneAddedRow_NamedByTheModuleAndPointingAtTheFile()
    {
        var row = RetroScanFoundRow.For(
            Source, Pool,
            "Commando",
            "Hubbard, Rob",
            "C64/Hubbard_Rob/Commando.sid",
            false,
            true);

        Assert.NotNull(row);
        Assert.Equal(MediaScanItemStatus.Added, row!.Status);
        // Named by the module (the file), with its collection as the subtitle for context — not the
        // collection as the row itself. The path is the module file's, not the collection directory's.
        Assert.Equal("Commando", row.Name);
        Assert.Equal("Hubbard, Rob", row.Subtitle);
        Assert.Equal("C64/Hubbard_Rob/Commando.sid", row.RelativePath);
        Assert.Equal(Pool, row.PoolId);
        Assert.Equal(Source, row.Source);
    }

    [Fact]
    public void ChangedExistingFile_YieldsOneUpdatedRow()
    {
        var row = RetroScanFoundRow.For(
            Source, Pool, "Delta", "Galway, Martin", "C64/Delta.sid",
            true, true);

        Assert.NotNull(row);
        Assert.Equal(MediaScanItemStatus.Updated, row!.Status);
        Assert.Equal("Delta", row.Name);
    }

    [Fact]
    public void UnchangedFile_YieldsNoRow()
    {
        // A file whose subsongs all reconciled unchanged contributes nothing, so a clean re-scan stays silent.
        var row = RetroScanFoundRow.For(
            Source, Pool, "Delta", "Galway, Martin", "C64/Delta.sid",
            true, false);

        Assert.Null(row);
    }

    [Fact]
    public void UnreadableFile_YieldsAWarningRow_NamedByTheFileWithTheReasonAsSubtitle()
    {
        // A module no player could read is surfaced as an amber Warning row (not swallowed into the log), named
        // by the file with the short reason in the subtitle so the user sees why nothing was added for it. It is
        // a non-fatal skip, so it warns rather than reads as a failure.
        var row = RetroScanFoundRow.Warning(
            Source, Pool,
            "GREG - Odyssey.mod",
            "No player for this format",
            "Mods/Groove and funk/GREG - Odyssey.mod");

        Assert.Equal(MediaScanItemStatus.Warning, row.Status);
        Assert.Equal("GREG - Odyssey.mod", row.Name);
        Assert.Equal("No player for this format", row.Subtitle);
        Assert.Equal("Mods/Groove and funk/GREG - Odyssey.mod", row.RelativePath);
        Assert.Equal(Pool, row.PoolId);
        Assert.Equal(Source, row.Source);
    }
}