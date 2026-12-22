// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Globalization;
using System.Text.RegularExpressions;

namespace Aurena.Audio;

// Reading a rate out of what `pactl` prints. Kept apart from the process that produces the text so the
// parsing — the part that can actually be got wrong — is testable without a running sound server.
//
// Two questions are asked of two commands. `pactl info` names the default sink and the server's default
// sample specification; `pactl list sinks short` gives one line per sink, including the spec each is
// running at. The sink's own rate is the better answer, and the server default is the fallback for a sink
// that is no longer listed.
internal static partial class PulseAudioOutput
{
    /// <summary>The sink the server sends audio to unless told otherwise, or null when it says nothing.</summary>
    internal static string? ParseDefaultSink(string pactlInfo)
    {
        var match = DefaultSinkPattern().Match(pactlInfo);
        return match.Success ? match.Groups[1].Value.Trim() : null;
    }

    /// <summary>The server's default rate — the fallback answer, in Hz, or 0 when absent.</summary>
    internal static int ParseDefaultSpecificationRate(string pactlInfo)
        => ReadRate(DefaultSpecificationPattern().Match(pactlInfo));

    /// <summary>
    ///     The ALSA device behind a named sink, as alsasink wants it ("hw:0,0"), from the properties block
    ///     of `pactl list sinks`. Null when the sink is not ALSA-backed (a null sink, a network sink) or
    ///     the card cannot be told — both of which mean there is nothing safe to open directly.
    /// </summary>
    internal static string? ParseSinkAlsaDevice(string pactlListing, string? sinkName)
    {
        if (string.IsNullOrWhiteSpace(sinkName))
        {
            return null;
        }

        // The listing is one block per sink; find the one whose Name matches and read only its properties,
        // because every block carries an alsa.card and taking the first would pick an arbitrary sink.
        var blocks = pactlListing.Split("Sink #", StringSplitOptions.RemoveEmptyEntries);
        foreach (var block in blocks)
        {
            var name = SinkNamePattern().Match(block);
            if (!name.Success || name.Groups[1].Value.Trim() != sinkName)
            {
                continue;
            }

            var card = AlsaCardPattern().Match(block);
            var device = AlsaDevicePattern().Match(block);
            return card.Success && device.Success
                ? $"hw:{card.Groups[1].Value},{device.Groups[1].Value}"
                : null;
        }

        return null;
    }

    /// <summary>
    ///     The rate a named sink is running at, from the short listing's tab-separated columns
    ///     (index, name, module, specification, state), or 0 when that sink is not in the list.
    /// </summary>
    internal static int ParseSinkRate(string pactlShortListing, string? sinkName)
    {
        if (string.IsNullOrWhiteSpace(sinkName))
        {
            return 0;
        }

        foreach (var line in pactlShortListing.Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            var columns = line.Split('\t', StringSplitOptions.TrimEntries);
            if (columns.Length >= 4 && columns[1] == sinkName)
            {
                return ReadRate(RatePattern().Match(columns[3]));
            }
        }

        return 0;
    }

    // A rate no hardware runs at is a parse that went wrong (or a server mid-change), and is reported as
    // not knowing rather than passed on.
    private static int ReadRate(Match match)
        => match.Success
           && int.TryParse(match.Groups[1].Value, NumberStyles.None, CultureInfo.InvariantCulture, out var rate)
           && rate is > 1000 and < 800000
            ? rate
            : 0;

    [GeneratedRegex(@"^\s*Default Sink:\s*(.+)$", RegexOptions.Multiline)]
    private static partial Regex DefaultSinkPattern();

    [GeneratedRegex(@"^\s*Default Sample Specification:.*?(\d+)\s*Hz", RegexOptions.Multiline)]
    private static partial Regex DefaultSpecificationPattern();

    [GeneratedRegex(@"(\d+)\s*Hz")]
    private static partial Regex RatePattern();

    [GeneratedRegex(@"^\s*Name:\s*(.+)$", RegexOptions.Multiline)]
    private static partial Regex SinkNamePattern();

    [GeneratedRegex("""^\s*alsa\.card\s*=\s*"(\d+)"\s*$""", RegexOptions.Multiline)]
    private static partial Regex AlsaCardPattern();

    [GeneratedRegex("""^\s*alsa\.device\s*=\s*"(\d+)"\s*$""", RegexOptions.Multiline)]
    private static partial Regex AlsaDevicePattern();
}
