// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Xunit;
using Xunit.Abstractions;
using SfAsap = Sf.Asap;

namespace Asap.Tests;

// The emulation core (asap.cs) is a *generated* source file — the ASAP engine transpiled from Fusion (fut)
// to C#. Regenerating it from a different upstream release silently changes engine behaviour that AsapWorker
// was written against (buffer semantics, Generate's short-read-means-ended contract, channel reporting).
// These pins turn that invisible drift into a red test: if asap.cs is re-transpiled, the version constant
// moves and this fails loudly, prompting a re-verification of the worker rather than a mystery regression.
//   dotnet test --filter AsapEngineVersionTests -l "console;verbosity=detailed"
public sealed class AsapEngineVersionTests(ITestOutputHelper output)
{
    private const string PinnedVersion = "8.0.0";

    [Fact]
    public void Vendored_engine_is_the_pinned_ASAP_version()
    {
        output.WriteLine($"ASAPInfo.Version = {SfAsap.ASAPInfo.Version} " +
                         $"({SfAsap.ASAPInfo.VersionMajor}.{SfAsap.ASAPInfo.VersionMinor}.{SfAsap.ASAPInfo.VersionMicro})");

        Assert.Equal(PinnedVersion, SfAsap.ASAPInfo.Version);
        Assert.Equal(8, SfAsap.ASAPInfo.VersionMajor);
        Assert.Equal(0, SfAsap.ASAPInfo.VersionMinor);
        Assert.Equal(0, SfAsap.ASAPInfo.VersionMicro);
    }

    // The string constant and the numeric parts are generated independently; a botched regeneration could
    // move one and not the other. Assert they agree, so neither half can drift unnoticed.
    [Fact]
    public void Version_string_agrees_with_its_numeric_parts()
    {
        var composed = $"{SfAsap.ASAPInfo.VersionMajor}.{SfAsap.ASAPInfo.VersionMinor}.{SfAsap.ASAPInfo.VersionMicro}";
        Assert.Equal(SfAsap.ASAPInfo.Version, composed);
    }
}