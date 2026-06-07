// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Podcast.Plugin.Discovery;
using Xunit;

namespace Audora.Tests.Podcast;

public class PodcastIndexAuthTests
{
    [Fact]
    public void ComputeAuthHash_MatchesKnownSha1Vector()
    {
        // Arrange
        // sha1("key" + "secret" + "1")
        const string expected = "2191f3da8abf9c31d9b64a887ffc5949ad0a35d4";

        // Act
        var hash = PodcastIndexDirectory.ComputeAuthHash("key", "secret", "1");

        // Assert
        Assert.Equal(expected, hash);
    }

    [Fact]
    public void ComputeAuthHash_IsLowercaseHexOf40Chars()
    {
        // Act
        var hash = PodcastIndexDirectory.ComputeAuthHash("anyKey", "anySecret", "1700000000");

        // Assert
        Assert.Equal(40, hash.Length);
        Assert.All(hash, c => Assert.True(char.IsAsciiDigit(c) || c is >= 'a' and <= 'f'));
    }
}
