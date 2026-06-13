// --------------------------------------------------------------
//  Copyright (c) 2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Text.Json;
using Aurena.UI;
using Gst;

namespace AudioTransformation.Plugin.Encoding.Formats.Mp3;

internal class Mp3FormatDescriptor : IEncodingFormatDescriptor
{
    public EncodingFormat Format => EncodingFormat.Mp3;
    public string DisplayName => "MP3";
    public string FileExtension => "mp3";
    public Type ViewModelType => typeof(Mp3SettingsViewModel);
    public Type ViewType => typeof(Mp3SettingsView);

    public IFormatSettingsViewModel CreateDefaultViewModel()
    {
        return new Mp3SettingsViewModel();
    }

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
        m.VbrMinBitrate = settings.VbrMinBitrate;
        m.VbrMaxBitrate = settings.VbrMaxBitrate;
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
            VbrMinBitrate = m.VbrMinBitrate,
            VbrMaxBitrate = m.VbrMaxBitrate,
            EngineQuality = m.EngineQuality,
            Mono = m.Mono
        }, EncodingJsonContext.Default.Mp3ProfileSettings);
    }

    public string CreateDefaultData()
    {
        return JsonSerializer.Serialize(new Mp3ProfileSettings(), EncodingJsonContext.Default.Mp3ProfileSettings);
    }

    public Element BuildGStreamerEncoder(string data)
    {
        var settings = JsonSerializer.Deserialize(data, EncodingJsonContext.Default.Mp3ProfileSettings) ??
                       new Mp3ProfileSettings();
        var encoder = ElementFactory.Make("lamemp3enc", "encoder")
                      ?? throw new InvalidOperationException(
                          "GStreamer element 'lamemp3enc' not found. " +
                          "Install gstreamer1.0-plugins-ugly.");

        // lamemp3enc vbr enum: 0=off (CBR), 3=abr, 4=vbr-new
        switch (settings.Mode)
        {
            case Mp3Mode.CBR:
                encoder["vbr"] = 0;
                encoder["bitrate"] = settings.CbrBitrate;
                break;
            case Mp3Mode.VBR:
                encoder["vbr"] = 4;
                encoder["vbr-quality"] = settings.VbrQuality;
                if (settings.VbrMinBitrate > 0)
                {
                    encoder["vbr-min-bitrate"] = settings.VbrMinBitrate;
                }

                if (settings.VbrMaxBitrate > 0)
                {
                    encoder["vbr-max-bitrate"] = settings.VbrMaxBitrate;
                }

                break;
            case Mp3Mode.ABR:
                encoder["vbr"] = 3;
                encoder["vbr-mean-bitrate"] = settings.AbrMeanBitrate;
                if (settings.VbrMinBitrate > 0)
                {
                    encoder["vbr-min-bitrate"] = settings.VbrMinBitrate;
                }

                if (settings.VbrMaxBitrate > 0)
                {
                    encoder["vbr-max-bitrate"] = settings.VbrMaxBitrate;
                }

                break;
        }

        // encoding-engine-quality: 0=fast, 1=standard, 2=best
        encoder["encoding-engine-quality"] = (int)settings.EngineQuality;
        encoder["mono"] = settings.Mono;

        return encoder;
    }
}