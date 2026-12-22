// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
namespace Aurena.Hosts.Scan;

// Turns a workflow node's declared label ("Scan library", "Fetch artwork", "Analyse loudness") into the
// present-continuous phrase the Scan header shows while that node runs ("Scanning library", …). The node
// still owns its label; this is purely the header's live-status presentation, so the host adds no per-node
// phase text. Only the leading verb is inflected — the rest of the label rides along unchanged.
internal static class ScanActionPhrase
{
    public static string ToPresentContinuous(string label)
    {
        if (string.IsNullOrWhiteSpace(label))
        {
            return label;
        }

        var space = label.IndexOf(' ');
        var verb = space < 0 ? label : label[..space];
        var rest = space < 0 ? string.Empty : label[space..];
        return Gerund(verb) + rest;
    }

    // The -ing form of a single English verb, by the usual spelling rules: drop a silent trailing 'e'
    // (analyse → analysing), double a final consonant after a single-syllable consonant-vowel-consonant
    // (scan → scanning), otherwise just append (fetch → fetching).
    private static string Gerund(string verb)
    {
        var lower = verb.ToLowerInvariant();

        // Silent trailing 'e' (but not a double vowel like "see"): drop it before adding "ing".
        if (lower.Length >= 2 && lower[^1] == 'e' && !IsVowel(lower[^2]))
        {
            return verb[..^1] + "ing";
        }

        // Single-syllable consonant-vowel-consonant, final consonant not w/x/y: double the final consonant.
        if (IsSingleSyllable(lower) && EndsConsonantVowelConsonant(lower))
        {
            return verb + verb[^1] + "ing";
        }

        return verb + "ing";
    }

    private static bool IsSingleSyllable(string lower)
    {
        var groups = 0;
        var inVowelRun = false;
        foreach (var c in lower)
        {
            if (IsVowel(c))
            {
                if (!inVowelRun)
                {
                    groups++;
                }

                inVowelRun = true;
            }
            else
            {
                inVowelRun = false;
            }
        }

        return groups == 1;
    }

    private static bool EndsConsonantVowelConsonant(string lower)
        => lower.Length >= 3
           && !IsVowel(lower[^3])
           && IsVowel(lower[^2])
           && !IsVowel(lower[^1])
           && lower[^1] is not ('w' or 'x' or 'y');

    private static bool IsVowel(char c) => c is 'a' or 'e' or 'i' or 'o' or 'u';
}