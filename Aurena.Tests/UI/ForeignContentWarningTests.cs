// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core;
using Aurena.UI.Common;

namespace Aurena.Tests.UI;

// What the delete confirmation says when the collection's folder holds files it does not own. The wording
// lives in one place so the Albums and Retro dialogs warn in the same voice, differing only in the noun.
public sealed class ForeignContentWarningTests
{
    [Fact]
    public void NoForeignContent_IsNoWarningAtAll()
        => Assert.Null(ForeignContentWarning.For(FolderContentReport.Empty, "album"));

    [Fact]
    public void ManyFiles_AreCountedAndNamed_InTheCallersVocabulary()
    {
        var warning = ForeignContentWarning.For(
            new FolderContentReport(42, ["Ninja.sid", "Commando.sid", "notes.txt"]), "album");

        Assert.NotNull(warning);
        Assert.Contains("42 files", warning.Message);
        Assert.Contains("not part of this album", warning.Message);
        Assert.Contains("Ninja.sid, Commando.sid, notes.txt", warning.Message);

        // More were found than named, so the list is visibly incomplete rather than passing for the lot.
        Assert.Contains("…", warning.Message);
        Assert.Equal("Delete the whole folder, including the 42 unrelated files", warning.DeleteEverythingLabel);
    }

    [Fact]
    public void ASingleFile_ReadsInTheSingular()
    {
        var warning = ForeignContentWarning.For(new FolderContentReport(1, ["notes.txt"]), "collection");

        Assert.NotNull(warning);
        Assert.Contains("1 file that", warning.Message);
        Assert.Contains("not part of this collection", warning.Message);
        Assert.DoesNotContain("…", warning.Message);
        Assert.Equal("Delete the whole folder, including the 1 unrelated file", warning.DeleteEverythingLabel);
    }
}
