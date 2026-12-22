// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Microsoft.Extensions.Logging;
using ElementFactory = Gst.ElementFactory;
using GstCaps = Gst.Caps;
using GstRank = Gst.Rank;

namespace Aurena.Audio.GStreamer;

/// <summary>
///     Takes <c>mpg123audiodec</c> out of mp3 autoplugging, because libmpg123 cannot safely have two
///     decoders created at once — but only where something else can decode mp3 instead.
/// </summary>
/// <remarks>
///     <para>
///         <c>mpg123_new()</c> → <c>INT123_frame_init_par()</c> → <c>INT123_getcpuflags()</c> runs on
///         <b>every decoder instance</b>, with no once-guard and no lock, and it installs a
///         <b>process-wide</b> <c>SIGILL</c> handler, <c>sigsetjmp</c>s into a <b>single global</b>
///         <c>jmpbuf</c> (the library carries no thread-local storage at all), then executes a NEON
///         instruction to see whether it faults. Two threads creating mp3 decoders at the same moment race
///         that one buffer, and the <c>siglongjmp</c> restores a foreign or half-written context —
///         execution resumes at a garbage address.
///     </para>
///     <para>
///         Measured on Apple silicon: one thread creating 900 mpg123 decoders in sequence is clean, while
///         3, 8 and 16 threads all die with <c>SIGBUS</c> — <c>pc = lr = far = 0x1</c>, <c>x2</c> pointing
///         into <c>jmpbuf</c>, crashing out of <c>gst_audio_decoder_change_state</c>. The same race against
///         <c>avdec_mp3float</c> survived 4800 instances across 16 threads, so this is mpg123's alone.
///     </para>
///     <para>
///         It reaches us because <c>mpg123audiodec</c> ships at rank primary (256) and every alternative
///         sits at marginal (64), so <c>decodebin</c> picks it for every mp3. Rank is GStreamer's merit:
///         dropping mpg123 to <c>GST_RANK_NONE</c> removes it from autoplugging while leaving it
///         constructible by name, and the change is process-local — it is never written to the registry, so
///         no other application on the machine is affected.
///     </para>
///     <para>
///         The gate matters more than the demotion. Where mpg123 is the only mp3 decoder present (a Linux
///         box without gst-libav), demoting it would leave every mp3 in the library unplayable — a far
///         worse bug than a race. No alternative means mpg123 stays, and we say so in the log.
///     </para>
/// </remarks>
internal static class Mp3DecoderHardening
{
    internal const string Mpg123FactoryName = "mpg123audiodec";

    // GStreamer's own rank override, e.g. GST_PLUGIN_FEATURE_RANK=mpg123audiodec:NONE. It is how this
    // decision gets tested by hand, so an operator who has named mpg123 in it has the last word.
    private const string FeatureRankVariable = "GST_PLUGIN_FEATURE_RANK";

    // GST_ELEMENT_FACTORY_TYPE_DECODER is bit 0; the media-type bits start at 48 and audio is bit 50
    // (49 is video — verified against the live registry, since the binding exposes no constants).
    private const ulong DecoderFactories = 1UL << 0;
    private const ulong AudioMediaFactories = 1UL << 50;

    private const string Mp3Caps = "audio/mpeg, mpegversion=(int)1, layer=(int)3";

    /// <summary>
    ///     Demotes <c>mpg123audiodec</c> to <c>GST_RANK_NONE</c> when another mp3 decoder is installed.
    ///     Call once, after <c>Application.Init()</c> and before any pipeline is built.
    /// </summary>
    internal static void Apply(ILogger logger, string? featureRankOverride)
    {
        try
        {
            var decoders = FindMp3Decoders();
            var alternatives = decoders.Where(name => name != Mpg123FactoryName).ToList();
            var mpg123Present = decoders.Contains(Mpg123FactoryName);

            if (!ShouldDemote(mpg123Present, alternatives, featureRankOverride))
            {
                if (mpg123Present && alternatives.Count == 0)
                {
                    logger.LogWarning(
                        "GStreamer: mpg123audiodec is the only mp3 decoder installed, so it stays in use. It is "
                        + "not thread-safe to construct: decoding an mp3 while another mp3 decoder is being "
                        + "created can crash the process. Install gst-libav to get a safe alternative.");
                }

                return;
            }

            SetRank(Mpg123FactoryName, (uint)GstRank.None);
            logger.LogInformation(
                "GStreamer: demoted mpg123audiodec (unsafe to construct concurrently); mp3 will now decode "
                + "with one of {Alternatives}", string.Join(", ", alternatives));
        }
        catch (Exception ex)
        {
            // Never let a hardening step stop the audio stack coming up: the worst case without it is the
            // behaviour we have shipped until now.
            logger.LogError(ex, "GStreamer: could not apply the mp3 decoder hardening — leaving ranks as they are");
        }
    }

    /// <summary>
    ///     Whether to take mpg123 out of autoplugging: only when it is actually installed, something else
    ///     can decode mp3, and the operator has not pinned its rank themselves.
    /// </summary>
    internal static bool ShouldDemote(
        bool mpg123Present, IReadOnlyCollection<string> alternatives, string? featureRankOverride)
        => mpg123Present
           && alternatives.Count > 0
           && !NamesMpg123(featureRankOverride);

    // Both ElementFactory.Find and ElementFactory.ListGetElements hand back references that are ours —
    // measured: a factory arrives at refcount 3 and Dispose() returns it to 2, and a fresh enumeration puts
    // it back at 3. Every one is therefore released here and now. Leaving 125 of them to finalizers instead
    // pushes that many deferred unrefs onto the GLib loop, which crashed the test host inside
    // GLib.SignalClosure.Dispose — the deterministic-release rule earning its keep.

    /// <summary>The factory names of every installed decoder that accepts mp3 on its sink pad.</summary>
    internal static IReadOnlyList<string> FindMp3Decoders()
    {
        using var caps = GstCaps.FromString(Mp3Caps);
        var names = new List<string>();

        foreach (var factory in ElementFactory.ListGetElements(DecoderFactories | AudioMediaFactories, GstRank.None))
        {
            using (factory)
            {
                if (factory.CanSinkAnyCaps(caps))
                {
                    names.Add(factory.Name);
                }
            }
        }

        return names;
    }

    internal static uint? RankOf(string factoryName)
    {
        using var factory = ElementFactory.Find(factoryName);
        return factory?.Rank;
    }

    internal static void SetRank(string factoryName, uint rank)
    {
        using var factory = ElementFactory.Find(factoryName);
        if (factory is not null)
        {
            factory.Rank = rank;
        }
    }

    // The variable is a comma-separated list of factory:rank pairs, so match the factory name on its own
    // rather than by substring — "mpg123audiodec2" is a different factory and says nothing about this one.
    private static bool NamesMpg123(string? featureRankOverride)
        => featureRankOverride?
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Any(entry => entry.Split(':', 2)[0].Trim()
                .Equals(Mpg123FactoryName, StringComparison.OrdinalIgnoreCase))
           ?? false;

    /// <summary>The operator's rank override as GStreamer itself would read it.</summary>
    internal static string? FeatureRankOverride() => Environment.GetEnvironmentVariable(FeatureRankVariable);
}
