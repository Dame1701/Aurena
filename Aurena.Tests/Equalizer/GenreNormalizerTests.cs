using Aurena.Core.Equalizer;

namespace Aurena.Tests.Equalizer;

// The normalizer is the front of the genre→preset pipeline. These cases mirror the real inconsistency
// found in the live library (mixed case, compound tags, junk buckets) documented in the plan.
public sealed class GenreNormalizerTests
{
    [Fact]
    public void Lowercases_AndDeduplicatesCaseVariants()
    {
        var result = GenreNormalizer.Normalize(["Rock", "rock", "ROCK"]);

        Assert.Equal(["rock"], result);
    }

    [Fact]
    public void SplitsCompoundTags_OnSlashAmpersandComma()
    {
        var result = GenreNormalizer.Normalize(["Electronica/Dance", "Rap & Hip-Hop", "Country, Folk"]);

        Assert.Equal(["electronica", "dance", "rap", "hip hop", "country", "folk"], result);
    }

    [Fact]
    public void CollapsesHyphensAndUnderscores_ToSpaces()
    {
        var result = GenreNormalizer.Normalize(["hip-hop", "trip_hop"]);

        Assert.Equal(["hip hop", "trip hop"], result);
    }

    [Fact]
    public void DoesNotSplit_RAndB()
    {
        var result = GenreNormalizer.Normalize(["R&B"]);

        Assert.Equal(["r&b"], result);
    }

    [Fact]
    public void DropsJunkBucketTags()
    {
        var result = GenreNormalizer.Normalize(["Other", "General", "Soundtrack", "Game", "Rock"]);

        Assert.Equal(["rock"], result);
    }

    [Fact]
    public void IgnoresEmptyAndWhitespaceEntries()
    {
        var result = GenreNormalizer.Normalize(["", "   ", "Jazz"]);

        Assert.Equal(["jazz"], result);
    }
}
