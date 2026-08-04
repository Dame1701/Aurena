// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Core.Models;
using Aurena.Core.TypedIds;
using RetroFormats.Plugin.Scan;

namespace RetroFormats.Plugin.Tests;

// HvscDetector identifies a High Voltage SID Collection by its one fixed marker — DOCUMENTS/Songlengths.md5
// directly beneath a base directory — so the SID song-length path can be filled in without the user browsing
// to it. These tests pin the marker, the C64Music/ wrapper fallback, and that a genuine base is required
// (an empty folder, or one with only a DOCUMENTS directory but no database, is not an HVSC).
public sealed class HvscDetectorTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("hvsc-detect").FullName;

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
            Directory.Delete(plain, recursive: true);
        }
    }

    private static void WriteMarker(string baseDir)
    {
        var documents = Path.Combine(baseDir, "DOCUMENTS");
        Directory.CreateDirectory(documents);
        File.WriteAllText(Path.Combine(documents, "Songlengths.md5"), "; HVSC Songlengths");
    }

    private static MediaPool PoolAt(string root) => new() { Id = MediaPoolId.Generate(), RootPath = root };

    public void Dispose() => Directory.Delete(_root, recursive: true);
}
