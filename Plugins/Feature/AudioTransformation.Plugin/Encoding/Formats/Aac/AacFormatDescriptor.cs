// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Text.Json;
using Gst;

namespace AudioTransformation.Plugin.Encoding.Formats.Aac;

internal class AacFormatDescriptor : IEncodingFormatDescriptor
{
    public EncodingFormat Format => EncodingFormat.Aac;
    public string DisplayName => "AAC";
    public string FileExtension => "m4a";
    public string StreamingContentType => "audio/aac";

    // Streaming uses raw ADTS, not M4A: the MP4 container writes its index (moov atom) at the end, so it can't
    // emit a byte until the whole track is encoded — fatal for progressive streaming. ADTS is frame-by-frame.
    public string StreamingFileExtension => "aac";

    public IFormatSettingsViewModel CreateDefaultViewModel()
        => new AacSettingsViewModel();

    public void PopulateViewModel(IFormatSettingsViewModel vm, string data)
    {
        var settings = string.IsNullOrEmpty(data)
            ? new AacProfileSettings()
            : JsonSerializer.Deserialize(data, EncodingJsonContext.Default.AacProfileSettings) ??
              new AacProfileSettings();
        var a = (AacSettingsViewModel)vm;
        a.RateControl = settings.RateControl;
        a.Bitrate = settings.Bitrate;
        a.VbrPreset = settings.VbrPreset;
        a.PeakBitrate = settings.PeakBitrate;
    }

    public string SerializeViewModel(IFormatSettingsViewModel vm)
    {
        var a = (AacSettingsViewModel)vm;
        return JsonSerializer.Serialize(new AacProfileSettings
        {
            RateControl = a.RateControl,
            Bitrate = a.Bitrate,
            VbrPreset = a.VbrPreset,
            PeakBitrate = a.PeakBitrate
        }, EncodingJsonContext.Default.AacProfileSettings);
    }

    public string CreateDefaultData()
        => JsonSerializer.Serialize(new AacProfileSettings(), EncodingJsonContext.Default.AacProfileSettings);

    public Element BuildGStreamerEncoder(string data)
    {
        var encoder = BuildAacEncoder(data);

        // Wrap in an MP4 (M4A) container. Raw ADTS has no duration field so TagLib can only
        // estimate from bitrate, which is wrong for VBR. mp4mux writes the exact duration in
        // the moov atom header, making it readable by TagLib and all media players.
        var mux = ElementFactory.Make("mp4mux", "mux")
                  ?? ElementFactory.Make("qtmux", "mux")
                  ?? throw new InvalidOperationException(
                      "No MP4 muxer found. " +
                      "Install gstreamer1.0-plugins-good (mp4mux/qtmux).");

        var bin = new Bin("encoder");
        bin.Add(encoder, mux);

        if (!encoder.Link(mux))
        {
            throw new InvalidOperationException("Failed to link AAC encoder → mp4mux.");
        }

        bin.AddPad(new GhostPad("sink", encoder.GetStaticPad("sink")));
        bin.AddPad(new GhostPad("src", mux.GetStaticPad("src")));

        return bin;
    }

    // The streamable AAC graph: encoder → aacparse framed as ADTS. Each ADTS frame carries its own header, so
    // the stream is playable from the first frame — unlike M4A, which needs the whole file. Duration isn't in
    // ADTS, but a stream doesn't need it: the client already has the track length from the Subsonic metadata.
    public Element BuildStreamingGStreamerEncoder(string data)
    {
        var encoder = BuildAacEncoder(data);

        var parse = ElementFactory.Make("aacparse", "parse")
                    ?? throw new InvalidOperationException(
                        "aacparse not found. Install gstreamer1.0-plugins-good.");
        var adts = ElementFactory.Make("capsfilter", "adts")
                   ?? throw new InvalidOperationException("GStreamer element 'capsfilter' not found.");
        adts["caps"] = Caps.FromString("audio/mpeg,mpegversion=4,stream-format=adts");

        var bin = new Bin("encoder");
        bin.Add(encoder, parse, adts);

        if (!encoder.Link(parse) || !parse.Link(adts))
        {
            throw new InvalidOperationException("Failed to link AAC encoder → aacparse → ADTS.");
        }

        bin.AddPad(new GhostPad("sink", encoder.GetStaticPad("sink")));
        bin.AddPad(new GhostPad("src", adts.GetStaticPad("src")));

        return bin;
    }

    // Clamp CBR's target to the streaming cap; for VBR, clamp the peak (its ceiling) when one is set —
    // otherwise VBR is quality-targeted and left alone (best-effort, as maxBitRate is advisory).
    public string ClampStreamingBitrate(string data, int maxBitRateKbps)
    {
        if (maxBitRateKbps <= 0)
        {
            return data;
        }

        var settings = JsonSerializer.Deserialize(data, EncodingJsonContext.Default.AacProfileSettings) ??
                       new AacProfileSettings();
        if (settings.RateControl == AacRateControl.CBR)
        {
            settings.Bitrate = Math.Min(settings.Bitrate, maxBitRateKbps);
        }
        else if (settings.PeakBitrate > 0)
        {
            settings.PeakBitrate = Math.Min(settings.PeakBitrate, maxBitRateKbps);
        }

        return JsonSerializer.Serialize(settings, EncodingJsonContext.Default.AacProfileSettings);
    }

    // Encoder element only (no container/framing), shared by the file (→ mp4mux) and streaming (→ ADTS) graphs.
    private static Element BuildAacEncoder(string data)
    {
        var settings = JsonSerializer.Deserialize(data, EncodingJsonContext.Default.AacProfileSettings) ??
                       new AacProfileSettings();

        // Prefer fdkaacenc — supports full CBR/VBR control.
        var fdkEncoder = ElementFactory.Make("fdkaacenc", "enc");
        if (fdkEncoder is not null)
        {
            if (settings.RateControl == AacRateControl.VBR)
            {
                fdkEncoder["rate-control"] = 1;
                fdkEncoder["vbr-preset"] = settings.VbrPreset;
                if (settings.PeakBitrate > 0)
                {
                    fdkEncoder["peak-bitrate"] = settings.PeakBitrate * 1000;
                }
            }
            else
            {
                fdkEncoder["rate-control"] = 0;
                fdkEncoder["bitrate"] = settings.Bitrate * 1000;
            }

            return fdkEncoder;
        }

        // Fall back to avenc_aac — CBR bitrate only.
        var avEncoder = ElementFactory.Make("avenc_aac", "enc")
                        ?? throw new InvalidOperationException(
                            "No AAC encoder found. " +
                            "Install gstreamer1.0-plugins-bad (fdkaacenc) or gstreamer1.0-libav (avenc_aac).");
        avEncoder["bitrate"] = settings.Bitrate * 1000;
        return avEncoder;
    }
}