// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Text.Json;
using Gst;

namespace AudioTransformation.Plugin.Encoding.Formats.Ogg;

internal class OggFormatDescriptor : IEncodingFormatDescriptor
{
    public EncodingFormat Format => EncodingFormat.Ogg;
    public string DisplayName => "OGG";
    public string FileExtension => "ogg";
    public string StreamingContentType => "audio/ogg";

    public IFormatSettingsViewModel CreateDefaultViewModel()
        => new OggSettingsViewModel();

    public void PopulateViewModel(IFormatSettingsViewModel vm, string data)
    {
        var settings = string.IsNullOrEmpty(data)
            ? new OggProfileSettings()
            : JsonSerializer.Deserialize(data, EncodingJsonContext.Default.OggProfileSettings) ??
              new OggProfileSettings();
        var o = (OggSettingsViewModel)vm;
        o.Mode = settings.Mode;
        o.Quality = settings.Quality;
        o.TargetBitrate = settings.TargetBitrate;
        o.MinBitrate = settings.MinBitrate;
        o.MaxBitrate = settings.MaxBitrate;
    }

    public string SerializeViewModel(IFormatSettingsViewModel vm)
    {
        var o = (OggSettingsViewModel)vm;
        return JsonSerializer.Serialize(new OggProfileSettings
        {
            Mode = o.Mode,
            Quality = o.Quality,
            TargetBitrate = o.TargetBitrate,
            MinBitrate = o.MinBitrate,
            MaxBitrate = o.MaxBitrate
        }, EncodingJsonContext.Default.OggProfileSettings);
    }

    public string CreateDefaultData()
        => JsonSerializer.Serialize(new OggProfileSettings(), EncodingJsonContext.Default.OggProfileSettings);

    public Element BuildGStreamerEncoder(string data)
    {
        var settings = JsonSerializer.Deserialize(data, EncodingJsonContext.Default.OggProfileSettings) ??
                       new OggProfileSettings();

        var vorbisenc = ElementFactory.Make("vorbisenc", "vorbisenc")
                        ?? throw new InvalidOperationException(
                            "GStreamer element 'vorbisenc' not found. " +
                            "Install gstreamer1.0-plugins-base.");
        var oggmux = ElementFactory.Make("oggmux", "oggmux")
                     ?? throw new InvalidOperationException(
                         "GStreamer element 'oggmux' not found. " +
                         "Install gstreamer1.0-plugins-base.");

        if (settings.Mode == OggMode.Bitrate)
        {
            vorbisenc["managed"] = true;
            vorbisenc["bitrate"] = settings.TargetBitrate * 1000;
            if (settings.MinBitrate > 0)
            {
                vorbisenc["min-bitrate"] = settings.MinBitrate * 1000;
            }

            if (settings.MaxBitrate > 0)
            {
                vorbisenc["max-bitrate"] = settings.MaxBitrate * 1000;
            }
        }
        else
        {
            vorbisenc["quality"] = settings.Quality / 10.0f;
        }

        var bin = new Bin("encoder");
        bin.Add(vorbisenc, oggmux);
        vorbisenc.Link(oggmux);

        bin.AddPad(new GhostPad("sink", vorbisenc.GetStaticPad("sink")));
        bin.AddPad(new GhostPad("src", oggmux.GetStaticPad("src")));

        return bin;
    }

    // Clamp the managed-bitrate mode to the streaming cap (target and any explicit ceiling; a floor above the
    // new ceiling is dropped to it). Quality mode has no bitrate number to reduce, so it's left alone.
    public string ClampStreamingBitrate(string data, int maxBitRateKbps)
    {
        if (maxBitRateKbps <= 0)
        {
            return data;
        }

        var settings = JsonSerializer.Deserialize(data, EncodingJsonContext.Default.OggProfileSettings) ??
                       new OggProfileSettings();
        if (settings.Mode == OggMode.Bitrate)
        {
            settings.TargetBitrate = Math.Min(settings.TargetBitrate, maxBitRateKbps);
            if (settings.MaxBitrate > 0)
            {
                settings.MaxBitrate = Math.Min(settings.MaxBitrate, maxBitRateKbps);
            }

            if (settings.MinBitrate > maxBitRateKbps)
            {
                settings.MinBitrate = maxBitRateKbps;
            }
        }

        return JsonSerializer.Serialize(settings, EncodingJsonContext.Default.OggProfileSettings);
    }
}