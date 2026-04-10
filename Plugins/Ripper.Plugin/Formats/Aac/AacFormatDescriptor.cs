// --------------------------------------------------------------
//  Copyright (c) 2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Text.Json;
using Audora.UI;
using Gst;

namespace Ripper.Plugin.Formats.Aac;

public class AacFormatDescriptor : IEncodingFormatDescriptor
{
    public EncodingFormat Format => EncodingFormat.Aac;
    public string DisplayName => "AAC";
    public string FileExtension => "aac";
    public Type ViewModelType => typeof(AacSettingsViewModel);
    public Type ViewType => typeof(AacSettingsView);

    public IFormatSettingsViewModel CreateDefaultViewModel()
    {
        return new AacSettingsViewModel();
    }

    public void PopulateViewModel(IFormatSettingsViewModel vm, string data)
    {
        var settings = string.IsNullOrEmpty(data)
            ? new AacProfileSettings()
            : JsonSerializer.Deserialize<AacProfileSettings>(data) ?? new AacProfileSettings();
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
        });
    }

    public string CreateDefaultData()
    {
        return JsonSerializer.Serialize(new AacProfileSettings());
    }

    public Element BuildGStreamerEncoder(string data)
    {
        var settings = JsonSerializer.Deserialize<AacProfileSettings>(data) ?? new AacProfileSettings();

        // Prefer fdkaacenc — supports full CBR/VBR control.
        var fdkEncoder = ElementFactory.Make("fdkaacenc", "encoder");
        if (fdkEncoder is not null)
        {
            if (settings.RateControl == AacRateControl.VBR)
            {
                fdkEncoder["rate-control"] = 1; // VBR
                fdkEncoder["vbr-preset"] = settings.VbrPreset;
                if (settings.PeakBitrate > 0)
                {
                    fdkEncoder["peak-bitrate"] = settings.PeakBitrate * 1000;
                }
            }
            else
            {
                fdkEncoder["rate-control"] = 0; // CBR
                fdkEncoder["bitrate"] = settings.Bitrate * 1000;
            }

            return fdkEncoder;
        }

        // Fall back to avenc_aac — CBR bitrate only.
        var encoder = ElementFactory.Make("avenc_aac", "encoder")
                      ?? throw new InvalidOperationException(
                          "No AAC encoder found. " +
                          "Install gstreamer1.0-plugins-bad (fdkaacenc) or gstreamer1.0-libav (avenc_aac).");
        encoder["bitrate"] = settings.Bitrate * 1000;
        return encoder;
    }
}