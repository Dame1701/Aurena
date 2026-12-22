// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Equaliser;

namespace Aurena.Tests.Equaliser;

// The normaliser is the front of the genre→preset pipeline. These cases mirror the real inconsistency
// found in the live library (mixed case, compound tags, junk buckets) documented in the plan.
public sealed class GenreNormaliserTests
{
    [Fact]
    public void Lowercases_AndDeduplicatesCaseVariants()
    {
        var result = GenreNormaliser.Normalise(["Rock", "rock", "ROCK"]);

        Assert.Equal(["rock"], result);
    }

    [Fact]
    public void SplitsCompoundTags_OnSlashAmpersandComma()
    {
        var result = GenreNormaliser.Normalise(["Electronica/Dance", "Rap & Hip-Hop", "Country, Folk"]);

        Assert.Equal(["electronica", "dance", "rap", "hip hop", "country", "folk"], result);
    }

    [Fact]
    public void CollapsesHyphensAndUnderscores_ToSpaces()
    {
        var result = GenreNormaliser.Normalise(["hip-hop", "trip_hop"]);

        Assert.Equal(["hip hop", "trip hop"], result);
    }

    [Fact]
    public void DoesNotSplit_RAndB()
    {
        var result = GenreNormaliser.Normalise(["R&B"]);

        Assert.Equal(["r&b"], result);
    }

    [Fact]
    public void DropsJunkBucketTags()
    {
        var result = GenreNormaliser.Normalise(["Other", "General", "Soundtrack", "Game", "Rock"]);

        Assert.Equal(["rock"], result);
    }

    [Fact]
    public void IgnoresEmptyAndWhitespaceEntries()
    {
        var result = GenreNormaliser.Normalise(["", "   ", "Jazz"]);

        Assert.Equal(["jazz"], result);
    }
}