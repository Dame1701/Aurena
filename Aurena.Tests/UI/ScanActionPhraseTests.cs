// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Hosts.Scan;

namespace Aurena.Tests.UI;

// ScanActionPhrase turns a node's declared label into the present-continuous phrase the Scan header shows
// while that node runs. Only the leading verb is inflected; the rest of the label is untouched.
public sealed class ScanActionPhraseTests
{
    [Theory]
    [InlineData("Scan library", "Scanning library")] // single-syllable CVC: double the final consonant
    [InlineData("Fetch artwork", "Fetching artwork")] // ends in a cluster: just append
    [InlineData("Analyse loudness", "Analysing loudness")] // silent trailing 'e': drop it
    public void ToPresentContinuous_InflectsTheLeadingVerb_AndKeepsTheRest(string label, string expected)
    {
        Assert.Equal(expected, ScanActionPhrase.ToPresentContinuous(label));
    }

    [Fact]
    public void ToPresentContinuous_PreservesTheVerbsCapitalisation()
    {
        Assert.Equal("Scanning library", ScanActionPhrase.ToPresentContinuous("Scan library"));
    }

    [Fact]
    public void ToPresentContinuous_HandlesASingleWordLabel()
    {
        Assert.Equal("Importing", ScanActionPhrase.ToPresentContinuous("Import"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void ToPresentContinuous_LeavesBlankInputUntouched(string label)
    {
        Assert.Equal(label, ScanActionPhrase.ToPresentContinuous(label));
    }
}