// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Models;
using Aurena.Core.TypedIds;
using RetroFormats.Plugin.Scan;

namespace RetroFormats.Plugin.Tests;

// HvscDetector identifies a High Voltage SID Collection by its one fixed marker — DOCUMENTS/Songlengths.md5
// directly beneath a base directory — so the SID song-length path can be filled in without the user browsing
// to it. These tests pin the marker, that the collection is found at any depth within a pool (the
// consolidated-pool case that previously went undetected), and that a genuine base is required (an empty
// folder, or one with only a DOCUMENTS directory but no database, is not an HVSC).
public sealed class HvscDetectorTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("hvsc-detect").FullName;

    public void Dispose() => Directory.Delete(_root, true);

    [Fact]
    public void ADirectoryWithTheSonglengthDatabase_IsAnHvscBase()
    {
        WriteMarker(_root);

        Assert.True(HvscDetector.IsHvscBase(_root));
    }

    [Fact]
    public void ADirectoryWithADocumentsFolderButNoDatabase_IsNotAnHvscBase()
    {
        Directory.CreateDirectory(Path.Combine(_root, "DOCUMENTS"));

        Assert.False(HvscDetector.IsHvscBase(_root));
    }

    [Fact]
    public void APoolRootedAtTheHvscBase_IsDetected()
    {
        WriteMarker(_root);

        Assert.Equal(_root, HvscDetector.Detect([PoolAt(_root)]));
    }

    // The unzipped HVSC is often nested under a C64Music/ folder, so a pool pointed at the parent still
    // resolves — to the wrapper, which is where DOCUMENTS actually lives.
    [Fact]
    public void APoolWhoseC64MusicChildIsTheBase_ResolvesToThatChild()
    {
        var wrapper = Path.Combine(_root, "C64Music");
        WriteMarker(wrapper);

        Assert.Equal(wrapper, HvscDetector.Detect([PoolAt(_root)]));
    }

    [Fact]
    public void APoolWithNoHvscLayout_IsNotDetected()
    {
        Assert.Null(HvscDetector.Detect([PoolAt(_root)]));
    }

    [Fact]
    public void ANonExistentPoolRoot_IsSkipped()
    {
        var missing = Path.Combine(_root, "not-mounted");

        Assert.Null(HvscDetector.Detect([PoolAt(missing)]));
    }

    // The first pool carrying the layout wins; a non-HVSC pool listed ahead of it is passed over, not fatal.
    [Fact]
    public void TheFirstPoolCarryingTheLayoutWins()
    {
        var plain = Directory.CreateTempSubdirectory("hvsc-plain").FullName;
        try
        {
            WriteMarker(_root);

            Assert.Equal(_root, HvscDetector.Detect([PoolAt(plain), PoolAt(_root)]));
        }
        finally
        {
            Directory.Delete(plain, true);
        }
    }

    // The consolidated-pool case: one big "Music" pool holding albums and retro alike, with the HVSC several
    // levels down (Music/Retro/HVSC/C64Music). Probing only the root and its C64Music child never reaches it,
    // so the collection went undetected, HvscPath stayed empty, and every SID was scanned with no song length.
    [Fact]
    public void ANestedCollectionInAConsolidatedPool_IsDetected()
    {
        var nested = Path.Combine(_root, "Retro", "HVSC", "C64Music");
        WriteMarker(nested);

        Assert.Equal(nested, HvscDetector.Detect([PoolAt(_root)]));
    }

    // Breadth-first, so a pool holding more than one candidate resolves to the shallowest rather than to
    // whichever the file system happened to enumerate first.
    [Fact]
    public void TheShallowestCollectionWins()
    {
        var shallow = Path.Combine(_root, "HVSC");
        var deep = Path.Combine(_root, "Archive", "Old", "HVSC");
        WriteMarker(deep);
        WriteMarker(shallow);

        Assert.Equal(shallow, HvscDetector.Detect([PoolAt(_root)]));
    }

    // Depth-agnostic: no guessed limit to fall the wrong side of, however the user has arranged the pool.
    [Fact]
    public void ADeeplyNestedCollection_IsStillDetected()
    {
        var deep = Path.Combine(_root, "a", "b", "c", "d", "e", "C64Music");
        WriteMarker(deep);

        Assert.Equal(deep, HvscDetector.Detect([PoolAt(_root)]));
    }

    // A collection copied through a case-folding file system keeps the layout but not the casing, so the
    // marker is matched case-insensitively rather than by exact name.
    [Fact]
    public void ACollectionWithDifferentlyCasedMarkerNames_IsDetected()
    {
        var nested = Path.Combine(_root, "Retro", "hvsc");
        var documents = Path.Combine(nested, "Documents");
        Directory.CreateDirectory(documents);
        File.WriteAllText(Path.Combine(documents, "songlengths.MD5"), "; HVSC Songlengths");

        Assert.Equal(nested, HvscDetector.Detect([PoolAt(_root)]));
    }

    private static void WriteMarker(string baseDir)
    {
        var documents = Path.Combine(baseDir, "DOCUMENTS");
        Directory.CreateDirectory(documents);
        File.WriteAllText(Path.Combine(documents, "Songlengths.md5"), "; HVSC Songlengths");
    }

    private static MediaPool PoolAt(string root) => new()
    {
        Id = MediaPoolId.Generate(),
        RootPath = root
    };
}