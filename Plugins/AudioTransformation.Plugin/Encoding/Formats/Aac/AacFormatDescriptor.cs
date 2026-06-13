// --------------------------------------------------------------
//  Copyright (c) 2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Text.Json;
using Aurena.UI;
using Gst;

namespace AudioTransformation.Plugin.Encoding.Formats.Aac;

internal class AacFormatDescriptor : IEncodingFormatDescriptor
{
    public EncodingFormat Format => EncodingFormat.Aac;
    public string DisplayName => "AAC";
    public string FileExtension => "m4a";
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
    {
        return JsonSerializer.Serialize(new AacProfileSettings(), EncodingJsonContext.Default.AacProfileSettings);
    }

    public Element BuildGStreamerEncoder(string data)
    {
        var settings = JsonSerializer.Deserialize(data, EncodingJsonContext.Default.AacProfileSettings) ??
                       new AacProfileSettings();

        // Prefer fdkaacenc — supports full CBR/VBR control.
        Element encoder;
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

            encoder = fdkEncoder;
        }
        else
        {
            // Fall back to avenc_aac — CBR bitrate only.
            var avEncoder = ElementFactory.Make("avenc_aac", "enc")
                            ?? throw new InvalidOperationException(
                                "No AAC encoder found. " +
                                "Install gstreamer1.0-plugins-bad (fdkaacenc) or gstreamer1.0-libav (avenc_aac).");
            avEncoder["bitrate"] = settings.Bitrate * 1000;
            encoder = avEncoder;
        }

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
}