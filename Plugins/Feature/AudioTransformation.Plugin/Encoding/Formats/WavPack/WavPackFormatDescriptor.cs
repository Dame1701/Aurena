// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Text.Json;
using Aurena.Audio.GStreamer.Native;

namespace AudioTransformation.Plugin.Encoding.Formats.WavPack;

internal class WavPackFormatDescriptor : IEncodingFormatDescriptor
{
    public EncodingFormat Format => EncodingFormat.WavPack;
    public string DisplayName => "WavPack";
    public string FileExtension => "wv";
    public string StreamingContentType => "audio/x-wavpack";

    public IFormatSettingsViewModel CreateDefaultViewModel()
        => new WavPackSettingsViewModel();

    public void PopulateViewModel(IFormatSettingsViewModel vm, string data)
    {
        var settings = string.IsNullOrEmpty(data)
            ? new WavPackProfileSettings()
            : JsonSerializer.Deserialize(data, EncodingJsonContext.Default.WavPackProfileSettings) ??
              new WavPackProfileSettings();
        var w = (WavPackSettingsViewModel)vm;
        w.Mode = settings.Mode;
        w.ExtraProcessing = settings.ExtraProcessing;
    }

    public string SerializeViewModel(IFormatSettingsViewModel vm)
    {
        var w = (WavPackSettingsViewModel)vm;
        return JsonSerializer.Serialize(new WavPackProfileSettings
        {
            Mode = w.Mode,
            ExtraProcessing = w.ExtraProcessing
        }, EncodingJsonContext.Default.WavPackProfileSettings);
    }

    public string CreateDefaultData()
        => JsonSerializer.Serialize(new WavPackProfileSettings(),
            EncodingJsonContext.Default.WavPackProfileSettings);

    // One element and no muxer: a WavPack block carries its own header, so wavpackenc's output already is the
    // file. Lossless only — wavpackenc turns lossy the moment `bitrate` or `bits-per-sample` is set, and its
    // hybrid mode writes the difference to a *second* output (the wvcsrc pad, a .wvc correction file), which is
    // a second filesink this seam has no way to attach. Neither property is touched here for that reason.
    public GstElement BuildGStreamerEncoder(string data)
    {
        var settings = JsonSerializer.Deserialize(data, EncodingJsonContext.Default.WavPackProfileSettings) ??
                       new WavPackProfileSettings();

        var encoder = GstElement.Make("wavpackenc", "encoder")
                      ?? throw new InvalidOperationException(
                          "GStreamer element 'wavpackenc' not found. " +
                          "Install gstreamer1.0-plugins-good.");

        encoder["mode"] = (int)ToElementMode(settings.Mode);
        encoder["extra-processing"] = (uint)Math.Clamp(settings.ExtraProcessing, 0, 6);

        return encoder;
    }

    // wavpackenc's own GstWavpackEncMode numbering starts at 1, not 0 — mapped rather than cast from ours, so
    // a stored profile keeps its meaning whatever GStreamer does with the enum.
    private static WavpackEncMode ToElementMode(WavPackCompressionMode mode)
        => mode switch
        {
            WavPackCompressionMode.Fast => WavpackEncMode.Fast,
            WavPackCompressionMode.High => WavpackEncMode.High,
            WavPackCompressionMode.VeryHigh => WavpackEncMode.VeryHigh,
            _ => WavpackEncMode.Normal
        };

    private enum WavpackEncMode
    {
        Fast = 1,
        Normal = 2,
        High = 3,
        VeryHigh = 4
    }
}
