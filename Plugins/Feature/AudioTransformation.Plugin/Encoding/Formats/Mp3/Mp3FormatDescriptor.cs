// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Text.Json;
using Aurena.Audio.GStreamer.Native;

namespace AudioTransformation.Plugin.Encoding.Formats.Mp3;

internal class Mp3FormatDescriptor : IEncodingFormatDescriptor
{
    // GstLameMP3EncTarget, as lamemp3enc names it: what the encoder optimises for.
    private const int TargetQuality = 0;
    private const int TargetBitrate = 1;

    public EncodingFormat Format => EncodingFormat.Mp3;
    public string DisplayName => "MP3";
    public string FileExtension => "mp3";
    public string StreamingContentType => "audio/mpeg";

    public IFormatSettingsViewModel CreateDefaultViewModel()
        => new Mp3SettingsViewModel();

    public void PopulateViewModel(IFormatSettingsViewModel vm, string data)
    {
        var settings = string.IsNullOrEmpty(data)
            ? new Mp3ProfileSettings()
            : JsonSerializer.Deserialize(data, EncodingJsonContext.Default.Mp3ProfileSettings) ??
              new Mp3ProfileSettings();
        var m = (Mp3SettingsViewModel)vm;
        m.Mode = settings.Mode;
        m.CbrBitrate = settings.CbrBitrate;
        m.VbrQuality = settings.VbrQuality;
        m.AbrMeanBitrate = settings.AbrMeanBitrate;
        m.EngineQuality = settings.EngineQuality;
        m.Mono = settings.Mono;
    }

    public string SerializeViewModel(IFormatSettingsViewModel vm)
    {
        var m = (Mp3SettingsViewModel)vm;
        return JsonSerializer.Serialize(new Mp3ProfileSettings
        {
            Mode = m.Mode,
            CbrBitrate = m.CbrBitrate,
            VbrQuality = m.VbrQuality,
            AbrMeanBitrate = m.AbrMeanBitrate,
            EngineQuality = m.EngineQuality,
            Mono = m.Mono
        }, EncodingJsonContext.Default.Mp3ProfileSettings);
    }

    public string CreateDefaultData()
        => JsonSerializer.Serialize(new Mp3ProfileSettings(), EncodingJsonContext.Default.Mp3ProfileSettings);

    public GstElement BuildGStreamerEncoder(string data)
    {
        var settings = JsonSerializer.Deserialize(data, EncodingJsonContext.Default.Mp3ProfileSettings) ??
                       new Mp3ProfileSettings();
        var encoder = GstElement.Make("lamemp3enc", "encoder")
                      ?? throw new InvalidOperationException(
                          "GStreamer element 'lamemp3enc' not found. " +
                          "Install gstreamer1.0-plugins-ugly.");

        // lamemp3enc chooses what to optimise for with target (0=quality, 1=bitrate) and then reads either
        // "quality" or "bitrate"/"cbr". The "vbr" and "vbr-*-bitrate" properties this used to set belong to
        // the long-deprecated "lame" element, so every mode threw PropertyNotFoundException before encoding
        // a single sample. lamemp3enc offers no min/max clamp at all, which is why neither is carried here.
        switch (settings.Mode)
        {
            case Mp3Mode.CBR:
                encoder["target"] = TargetBitrate;
                encoder["bitrate"] = settings.CbrBitrate;
                encoder["cbr"] = true;
                break;
            case Mp3Mode.VBR:
                encoder["target"] = TargetQuality;

                // "quality" is a float 0-9.999 where 0 is best, the same direction and range as the
                // setting's 0-9, so the level carries across unchanged.
                encoder["quality"] = (float)settings.VbrQuality;
                break;
            case Mp3Mode.ABR:
                // Average bitrate is the bitrate target without the constant-rate constraint: lame then
                // varies each frame around the requested mean.
                encoder["target"] = TargetBitrate;
                encoder["bitrate"] = settings.AbrMeanBitrate;
                encoder["cbr"] = false;
                break;
        }

        // encoding-engine-quality: 0=fast, 1=standard, 2=best
        encoder["encoding-engine-quality"] = (int)settings.EngineQuality;
        encoder["mono"] = settings.Mono;

        return encoder;
    }

    // Clamp the bitrate-oriented modes to the streaming cap; VBR is quality-targeted with no bitrate number
    // to reduce, so it's left alone (best-effort, as maxBitRate is advisory).
    public string ClampStreamingBitrate(string data, int maxBitRateKbps)
    {
        if (maxBitRateKbps <= 0)
        {
            return data;
        }

        var settings = JsonSerializer.Deserialize(data, EncodingJsonContext.Default.Mp3ProfileSettings) ??
                       new Mp3ProfileSettings();
        switch (settings.Mode)
        {
            case Mp3Mode.CBR:
                settings.CbrBitrate = Math.Min(settings.CbrBitrate, maxBitRateKbps);
                break;
            case Mp3Mode.ABR:
                settings.AbrMeanBitrate = Math.Min(settings.AbrMeanBitrate, maxBitRateKbps);
                break;
        }

        return JsonSerializer.Serialize(settings, EncodingJsonContext.Default.Mp3ProfileSettings);
    }
}