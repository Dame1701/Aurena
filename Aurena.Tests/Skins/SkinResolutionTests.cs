// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Skins;

namespace Aurena.Tests.Skins;

public sealed class SkinResolutionTests : IDisposable
{
    private readonly string _skinsDirectory;

    public SkinResolutionTests()
    {
        _skinsDirectory = Path.Combine(Path.GetTempPath(), "aurena-skin-resolve-tests", Path.GetRandomFileName());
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
    public void A_deleted_skin_resolves_as_missing_with_no_error()
    {
        // The user manually removed the skin folder while it was the selected skin — there is no manifest.
        var (outcome, definition, error) = SkinService.ResolveSkin(_skinsDirectory, "Anime");

        // Missing (so the caller falls back to Default) — crucially not a manifest error.
        Assert.Equal(SkinLoadOutcome.Missing, outcome);
        Assert.Null(definition);
        Assert.Null(error);
    }

    [Fact]
    public void A_valid_skin_resolves_as_loaded()
    {
        WriteManifest("Anime", """{"name":"Anime","schemaVersion":1}""");

        var (outcome, definition, error) = SkinService.ResolveSkin(_skinsDirectory, "Anime");

        Assert.Equal(SkinLoadOutcome.Loaded, outcome);
        Assert.NotNull(definition);
        Assert.Null(error);
    }

    [Fact]
    public void A_malformed_manifest_resolves_as_malformed_with_a_located_error()
    {
        WriteManifest("Broken", "{ this is not json");

        var (outcome, _, error) = SkinService.ResolveSkin(_skinsDirectory, "Broken");

        Assert.Equal(SkinLoadOutcome.Malformed, outcome);
        Assert.NotNull(error);
        Assert.Equal("Broken", error!.SkinName);
    }

    private void WriteManifest(string skinName, string json)
    {
        var folder = Path.Combine(_skinsDirectory, skinName);
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "skin.json"), json);
    }
}