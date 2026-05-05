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
        Element encoder;
        var fdkEncoder = ElementFactory.Make("fdkaacenc", "enc");
        if (fdkEncoder is not null)
        {
            if (settings.RateControl == AacRateControl.VBR)
            {
                fdkEncoder["rate-control"] = 1;
                fdkEncoder["vbr-preset"] = settings.VbrPreset;
                if (settings.PeakBitrate > 0)
                    fdkEncoder["peak-bitrate"] = settings.PeakBitrate * 1000;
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

        // aacparse re-frames the raw AAC bitstream as ADTS, which is what .aac files
        // expect and what TagLib requires to read the file.
        var aacparse = ElementFactory.Make("aacparse", "aacparse")
                       ?? throw new InvalidOperationException(
                           "GStreamer element 'aacparse' not found. " +
                           "Install gstreamer1.0-plugins-bad.");

        var adtsCaps = Caps.FromString("audio/mpeg,mpegversion=4,stream-format=adts");
        var capsfilter = ElementFactory.Make("capsfilter", "adts-caps")
                         ?? throw new InvalidOperationException("GStreamer element 'capsfilter' not found.");
        capsfilter["caps"] = adtsCaps;

        var bin = new Bin("encoder");
        bin.Add(encoder);
        bin.Add(aacparse);
        bin.Add(capsfilter);

        if (!encoder.Link(aacparse))
            throw new InvalidOperationException("Failed to link AAC encoder → aacparse.");
        if (!aacparse.Link(capsfilter))
            throw new InvalidOperationException("Failed to link aacparse → capsfilter.");

        bin.AddPad(new GhostPad("sink", encoder.GetStaticPad("sink")));
        bin.AddPad(new GhostPad("src", capsfilter.GetStaticPad("src")));

        return bin;
    }
}