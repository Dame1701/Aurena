// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Text.Json;
using Aurena.Audio.GStreamer.Native;

namespace AudioTransformation.Plugin.Encoding.Formats.Flac;

internal class FlacFormatDescriptor : IEncodingFormatDescriptor
{
    public EncodingFormat Format => EncodingFormat.Flac;
    public string DisplayName => "FLAC";
    public string FileExtension => "flac";
    public string StreamingContentType => "audio/flac";

    public IFormatSettingsViewModel CreateDefaultViewModel()
        => new FlacSettingsViewModel();

    public void PopulateViewModel(IFormatSettingsViewModel vm, string data)
    {
        var settings = string.IsNullOrEmpty(data)
            ? new FlacProfileSettings()
            : JsonSerializer.Deserialize(data, EncodingJsonContext.Default.FlacProfileSettings) ??
              new FlacProfileSettings();
        var f = (FlacSettingsViewModel)vm;
        f.CompressionLevel = settings.CompressionLevel;
        f.MidSideStereo = settings.MidSideStereo;
        f.LooseMidSideStereo = settings.LooseMidSideStereo;
        f.StreamableSubset = settings.StreamableSubset;
    }

    public string SerializeViewModel(IFormatSettingsViewModel vm)
    {
        var f = (FlacSettingsViewModel)vm;
        return JsonSerializer.Serialize(new FlacProfileSettings
        {
            CompressionLevel = f.CompressionLevel,
            MidSideStereo = f.MidSideStereo,
            LooseMidSideStereo = f.LooseMidSideStereo,
            StreamableSubset = f.StreamableSubset
        }, EncodingJsonContext.Default.FlacProfileSettings);
    }

    public string CreateDefaultData()
        => JsonSerializer.Serialize(new FlacProfileSettings(), EncodingJsonContext.Default.FlacProfileSettings);

    public GstElement BuildGStreamerEncoder(string data)
    {
        var settings = JsonSerializer.Deserialize(data, EncodingJsonContext.Default.FlacProfileSettings) ??
                       new FlacProfileSettings();
        var encoder = GstElement.Make("flacenc", "encoder")
                      ?? throw new InvalidOperationException(
                          "GStreamer element 'flacenc' not found. " +
                          "Install gstreamer1.0-plugins-good.");
        encoder["quality"] = (uint)settings.CompressionLevel;
        encoder["mid-side-stereo"] = settings.MidSideStereo;
        encoder["loose-mid-side-stereo"] = settings.LooseMidSideStereo;
        encoder["streamable-subset"] = settings.StreamableSubset;
        return encoder;
    }
}