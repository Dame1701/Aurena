// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core;

namespace Aurena.Audio;

// GStreamer is registry- and GObject-driven: elements are resolved by factory name, and configured by
// GObject property name — both strings the binding can't check at compile time. Centralising those literals
// here means each one is spelled exactly once, so a typo is a single-site fix instead of a silent no-op (a
// bad property set throws; a bad factory name returns null). Consumed by GStreamerPcmBridge and
// GStreamerEqualiserController.
internal static class GStreamerNames
{

    // The appsrc's output contract, taken straight from the bus format the bridge is currently running —
    // encoding included, so a rate or depth change is a new caps string rather than a new literal here.
    internal static string RawPcmCaps(PcmFormat format) => format.ToCaps();

    // Rate-only caps: constrains what passes without restating the encoding, so the capsfilters bracketing
    // the equaliser move the stream between rates and leave everything else to negotiate.
    internal static string RateOnlyCaps(int sampleRate) => $"audio/x-raw,rate={sampleRate}";

    // Factory names resolved against the plugin registry by GstElement.Make.
    internal static class Factories
    {
        internal const string AppSrc = "appsrc";
        internal const string AudioConvert = "audioconvert";
        internal const string AudioResample = "audioresample";
        internal const string Equaliser10Bands = "equalizer-10bands";
        internal const string Volume = "volume";
        internal const string CapsFilter = "capsfilter";
        internal const string PulseSink = "pulsesink";

        // The exclusive-output sinks. Optional by nature: each exists only on its own platform, and the
        // shared sink is what plays when one is missing.
        internal const string WasapiSink = "wasapisink";
        internal const string AlsaSink = "alsasink";
        internal const string AutoAudioSink = "autoaudiosink";

        // macOS's own sink, reached directly rather than through autoaudiosink when Aurena holds a device:
        // only the concrete element has the "device" property that pins which one is opened.
        internal const string OsxAudioSink = "osxaudiosink";
    }

    // Instance names — the readable id each element/pipeline is given in the graph.
    internal static class Elements
    {
        internal const string Source = "src";
        internal const string Convert = "convert";
        internal const string Resample = "resample";
        internal const string Equaliser = "eq";
        internal const string EqualiserUpCaps = "eq-up-caps";
        internal const string EqualiserDownResample = "eq-down-resample";
        internal const string EqualiserDownCaps = "eq-down-caps";
        internal const string Volume = "vol";
        internal const string OutputResample = "out-resample";
        internal const string OutputCaps = "out-caps";
        internal const string Sink = "sink";
        internal const string Pipeline = "pcm";
    }

    // GObject property names, set through the GstElement indexer.
    internal static class Properties
    {
        internal const string Device = "device";

        // wasapisink's exclusive-mode switch. Not present on every build, so it is always set defensively.
        internal const string Exclusive = "exclusive";
        internal const string Volume = "volume";
        internal const string Mute = "mute";

        // audioresample's filter quality, 0-10. GStreamer defaults it to 4; Aurena raises it because the
        // resample that survives following the source is the one the user cannot avoid.
        internal const string Quality = "quality";

        // capsfilter's caps. Set to a concrete rate to force a conversion upstream of it, or to ANY to make
        // the filter a no-op — how EQ oversampling is switched on and off without rebuilding the chain.
        internal const string Caps = "caps";

        // appsrc's timestamp format: "time" makes the PTS on every pushed buffer nanoseconds.
        internal const string Format = "format";

        // The 10-band equaliser exposes one gain property per band: band0 .. band9.
        internal static string Band(int index) => $"band{index}";
    }
}