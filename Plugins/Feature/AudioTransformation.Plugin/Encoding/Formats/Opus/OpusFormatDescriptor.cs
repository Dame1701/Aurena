// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Text.Json;
using Gst;

namespace AudioTransformation.Plugin.Encoding.Formats.Opus;

internal class OpusFormatDescriptor : IEncodingFormatDescriptor
{
    public EncodingFormat Format => EncodingFormat.Opus;
    public string DisplayName => "Opus";
    public string FileExtension => "opus";
    public string StreamingContentType => "audio/opus";

    public IFormatSettingsViewModel CreateDefaultViewModel()
        => new OpusSettingsViewModel();

    public void PopulateViewModel(IFormatSettingsViewModel vm, string data)
    {
        var settings = string.IsNullOrEmpty(data)
            ? new OpusProfileSettings()
            : JsonSerializer.Deserialize(data, EncodingJsonContext.Default.OpusProfileSettings) ??
              new OpusProfileSettings();
        var o = (OpusSettingsViewModel)vm;
        o.Bitrate = settings.Bitrate;
        o.BitrateMode = settings.BitrateMode;
        o.Complexity = settings.Complexity;
    }

    public string SerializeViewModel(IFormatSettingsViewModel vm)
    {
        var o = (OpusSettingsViewModel)vm;
        return JsonSerializer.Serialize(new OpusProfileSettings
        {
            Bitrate = o.Bitrate,
            BitrateMode = o.BitrateMode,
            Complexity = o.Complexity
        }, EncodingJsonContext.Default.OpusProfileSettings);
    }

    public string CreateDefaultData()
        => JsonSerializer.Serialize(new OpusProfileSettings(), EncodingJsonContext.Default.OpusProfileSettings);

    public Element BuildGStreamerEncoder(string data)
    {
        var settings = JsonSerializer.Deserialize(data, EncodingJsonContext.Default.OpusProfileSettings) ??
                       new OpusProfileSettings();

        var opusenc = ElementFactory.Make("opusenc", "opusenc")
                      ?? throw new InvalidOperationException(
                          "GStreamer element 'opusenc' not found. " +
                          "Install gstreamer1.0-plugins-base.");

        // An .opus file is Opus in an Ogg container — opusenc emits audio/x-opus and nothing else, so the mux
        // is not optional the way it is for a format whose raw frames are already a file.
        var oggmux = ElementFactory.Make("oggmux", "oggmux")
                     ?? throw new InvalidOperationException(
                         "GStreamer element 'oggmux' not found. " +
                         "Install gstreamer1.0-plugins-base.");

        opusenc["bitrate"] = settings.Bitrate * 1000;
        opusenc["bitrate-type"] = (int)ToElementBitrateType(settings.BitrateMode);
        opusenc["complexity"] = Math.Clamp(settings.Complexity, 0, 10);

        var bin = new Bin("encoder");
        bin.Add(opusenc, oggmux);

        if (!opusenc.Link(oggmux))
        {
            throw new InvalidOperationException("Failed to link opusenc → oggmux.");
        }

        bin.AddPad(new GhostPad("sink", opusenc.GetStaticPad("sink")));
        bin.AddPad(new GhostPad("src", oggmux.GetStaticPad("src")));

        return bin;
    }

    // Every Opus mode carries a bitrate number, VBR included — there the target is an average rather than a
    // ceiling, but it is still the knob that decides the rate, so all three clamp. That is unlike Ogg/Vorbis,
    // whose quality mode has no number to reduce.
    public string ClampStreamingBitrate(string data, int maxBitRateKbps)
    {
        if (maxBitRateKbps <= 0)
        {
            return data;
        }

        var settings = JsonSerializer.Deserialize(data, EncodingJsonContext.Default.OpusProfileSettings) ??
                       new OpusProfileSettings();
        settings.Bitrate = Math.Min(settings.Bitrate, maxBitRateKbps);

        return JsonSerializer.Serialize(settings, EncodingJsonContext.Default.OpusProfileSettings);
    }

    // The nicks opusenc's own GstOpusEncBitrateType enum uses: 0 cbr, 1 vbr, 2 constrained-vbr. Mapped rather
    // than shared so the stored setting is ours and a GStreamer renumbering can't silently change a profile.
    private static OpusEncBitrateType ToElementBitrateType(OpusBitrateMode mode)
        => mode switch
        {
            OpusBitrateMode.Cbr => OpusEncBitrateType.Cbr,
            OpusBitrateMode.Vbr => OpusEncBitrateType.Vbr,
            _ => OpusEncBitrateType.ConstrainedVbr
        };

    private enum OpusEncBitrateType
    {
        Cbr = 0,
        Vbr = 1,
        ConstrainedVbr = 2
    }
}
