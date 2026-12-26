// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Skins;

namespace Aurena.Tests.Skins;

public sealed class SkinListingTests : IDisposable
{
    private readonly string _skinsDirectory;

    public SkinListingTests()
    {
        _skinsDirectory = Path.Combine(Path.GetTempPath(), "aurena-skin-listing-tests", Path.GetRandomFileName());
        Directory.CreateDirectory(_skinsDirectory);
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(_skinsDirectory, true);
        }
        catch (IOException)
        {
        }
    }

    [Fact]
    public void Skins_are_listed_alphabetically_after_default_whatever_their_case()
    {
        foreach (var name in new[] { "telemetry", "Sovereign", "aurora", "Meridian", "Baroque" })
        {
            WriteManifest(name);
        }

        var names = SkinService.ListSkins(_skinsDirectory);

        Assert.Equal(["Default", "aurora", "Baroque", "Meridian", "Sovereign", "telemetry"], names);
    }

    [Fact]
    public void A_folder_without_a_manifest_is_not_listed()
    {
        WriteManifest("Aurora");
        Directory.CreateDirectory(Path.Combine(_skinsDirectory, "NotASkin"));

        var names = SkinService.ListSkins(_skinsDirectory);

        Assert.Equal(["Default", "Aurora"], names);
    }

    private void WriteManifest(string skinName)
    {
        var folder = Path.Combine(_skinsDirectory, skinName);
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "skin.json"), $$"""{"name":"{{skinName}}","schemaVersion":1}""");
    }
}
