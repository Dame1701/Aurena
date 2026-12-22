// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Albums.Plugin.Metadata;

// How well a MusicBrainz recording fits what the file's own tags say. Pure: the identifier decides which
// recordings to look up; this decides which of them to believe.
internal static class MatchScorer
{
    private static readonly char[] WordSeparators = [' ', '-', '_', '.', ',', '\'', '(', ')'];

    // Orders candidates against each other: AcoustID's score, nudged by how closely the tags agree.
    public static double CombinedScore(MusicBrainzRecording recording, EmbeddedTags tags)
    {
        var hasTitle = !string.IsNullOrWhiteSpace(tags.Title);
        var hasArtist = !string.IsNullOrWhiteSpace(tags.Artist);

        if (!hasTitle && !hasArtist)
        {
            return recording.Confidence;
        }

        var titleSimilarity = hasTitle ? TokenOverlap(tags.Title, recording.Title) : 0.5;
        var artistSimilarity = hasArtist ? TokenOverlap(tags.Artist, recording.Artist) : 0.5;
        return recording.Confidence * 0.6 + (titleSimilarity + artistSimilarity) / 2.0 * 0.4;
    }

    // The confidence reported for the chosen recording: AcoustID's score, scaled down when the tags disagree.
    public static double AdjustedConfidence(MusicBrainzRecording recording, EmbeddedTags tags)
    {
        var hasTitle = !string.IsNullOrWhiteSpace(tags.Title);
        var hasArtist = !string.IsNullOrWhiteSpace(tags.Artist);

        if (!hasTitle && !hasArtist)
        {
            return recording.Confidence;
        }

        var titleSimilarity = hasTitle ? TokenOverlap(tags.Title, recording.Title) : 1.0;
        var artistSimilarity = hasArtist ? TokenOverlap(tags.Artist, recording.Artist) : 1.0;
        return recording.Confidence * (0.5 + (titleSimilarity + artistSimilarity) / 2.0 * 0.5);
    }

    // The share of words two names have in common, 0 (none) to 1 (the same words).
    public static double TokenOverlap(string a, string b)
    {
        var aWords = a.ToLowerInvariant().Split(WordSeparators, StringSplitOptions.RemoveEmptyEntries).ToHashSet();
        var bWords = b.ToLowerInvariant().Split(WordSeparators, StringSplitOptions.RemoveEmptyEntries);

        if (aWords.Count == 0)
        {
            return 0;
        }

        return (double)bWords.Count(aWords.Contains) / Math.Max(aWords.Count, bWords.Length);
    }
}
