// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Podcast.Plugin.Episodes;

namespace Podcast.Plugin.Tests;

public class EpisodeTitleNumberTests
{
    [Theory]
    [InlineData("Episode 137 - Dean Lamp Walks Free", 137)]
    [InlineData("Episode 372: Retro Waffle - Revenge Of The Birds!", 372)]
    [InlineData("Ep. 12 - Something", 12)]
    [InlineData("Ep 12 - Something", 12)]
    [InlineData("#143 - The One About Cheese", 143)]
    [InlineData("143. The One About Cheese", 143)]
    [InlineData("143: The One About Cheese", 143)]
    [InlineData("  Episode 5 - Leading Whitespace", 5)]
    [InlineData("EPISODE 5 - Shouty", 5)]
    // Half-episodes: interstitials that sit between two numbered episodes. Truncating to the integer
    // collides with the real episode of that number.
    [InlineData("Ep 97.5 - Pickford Brothers Interview", 97.5)]
    [InlineData("Episode 199.5 Super Cars 2", 199.5)]
    [InlineData("#143.5 - Half Measures", 143.5)]
    public void Parse_ReadsALeadingEpisodeNumber(string title, double expected)
    {
        // Act
        var number = EpisodeTitleNumber.Parse(title);

        // Assert
        Assert.Equal((decimal)expected, number);
    }

    [Theory]
    // A number must LEAD the title — this one is a bonus item whose name merely mentions an episode.
    [InlineData("Jumanji CWS - Episode 1007")]
    [InlineData("King Penagor Has Live Show Questions - Second Show Announced")]
    [InlineData("All You Can Eat... Really?! - Jimmy on British Vs American Diets")]
    [InlineData("A taste of what is happening in The Back Room")]
    // A bare leading number needs a separator after it, or any title opening with a year matches.
    [InlineData("2025 was a big year for us")]
    [InlineData("")]
    [InlineData(null)]
    public void Parse_ReturnsNullWhenTheTitleDoesNotLeadWithANumber(string? title)
    {
        // Act
        var number = EpisodeTitleNumber.Parse(title);

        // Assert
        Assert.Null(number);
    }
}
