// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
namespace Aurena.Audio;

// GStreamer is registry- and GObject-driven: elements are resolved by factory name, and configured by
// GObject property name — both strings the binding can't check at compile time. Centralising those literals
// here means each one is spelled exactly once, so a typo is a single-site fix instead of a silent no-op (a
// bad property set throws; a bad factory name returns null). Consumed by GStreamerPcmBridge and
// GStreamerEqualiserController.
internal static class GStreamerNames
{

    // The appsrc's fixed output contract: signed 16-bit little-endian interleaved PCM (the format PcmMix
    // mixes in), parameterised only by the bridge's sample rate and channel count.
    internal static string RawPcmCaps(int sampleRate, int channelCount) =>
        $"audio/x-raw,format=S16LE,rate={sampleRate},channels={channelCount},layout=interleaved";

    // Factory names resolved against the plugin registry by ElementFactory.Make / typed-element ctors.
    internal static class Factories
    {
        internal const string AudioConvert = "audioconvert";
        internal const string AudioResample = "audioresample";
        internal const string Equaliser10Bands = "equalizer-10bands";
        internal const string Spectrum = "spectrum";
        internal const string Volume = "volume";
        internal const string PulseSink = "pulsesink";
        internal const string AutoAudioSink = "autoaudiosink";
    }

    // Instance names — the readable id each element/pipeline is given in the graph.
    internal static class Elements
    {
        internal const string Source = "src";
        internal const string Convert = "convert";
        internal const string Resample = "resample";
        internal const string Equaliser = "eq";
        internal const string Volume = "vol";
        internal const string Sink = "sink";
        internal const string Pipeline = "pcm";
    }

    // GObject property names, set through the Element string indexer.
    internal static class Properties
    {
        internal const string Device = "device";
        internal const string Bands = "bands";
        internal const string Threshold = "threshold";
        internal const string PostMessages = "post-messages";
        internal const string Interval = "interval";
        internal const string MessageMagnitude = "message-magnitude";
        internal const string MessagePhase = "message-phase";
        internal const string FrequencyScale = "frequency-scale";
        internal const string Volume = "volume";
        internal const string Mute = "mute";

        // The 10-band equaliser exposes one gain property per band: band0 .. band9.
        internal static string Band(int index) => $"band{index}";
    }
}