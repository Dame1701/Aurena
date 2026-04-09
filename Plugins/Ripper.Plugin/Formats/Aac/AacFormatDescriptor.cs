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

    public IFormatSettingsViewModel CreateDefaultViewModel() => new AacSettingsViewModel();

    public void PopulateViewModel(IFormatSettingsViewModel vm, string data)
    {
        var settings = string.IsNullOrEmpty(data)
            ? new AacProfileSettings()
            : JsonSerializer.Deserialize<AacProfileSettings>(data) ?? new AacProfileSettings();
        ((AacSettingsViewModel)vm).Bitrate = settings.Bitrate;
    }

    public string SerializeViewModel(IFormatSettingsViewModel vm)
    {
        var a = (AacSettingsViewModel)vm;
        return JsonSerializer.Serialize(new AacProfileSettings { Bitrate = a.Bitrate });
    }

    public string CreateDefaultData() =>
        JsonSerializer.Serialize(new AacProfileSettings());

    public Element BuildGStreamerEncoder(string data)
    {
        var settings = JsonSerializer.Deserialize<AacProfileSettings>(data) ?? new AacProfileSettings();
        var bitrateInBps = settings.Bitrate * 1000;

        // Prefer fdk-aac (better quality); fall back to libav AAC encoder.
        var encoder = ElementFactory.Make("fdkaacenc", "encoder")
                      ?? ElementFactory.Make("avenc_aac", "encoder")
                      ?? throw new InvalidOperationException(
                          "No AAC encoder found. " +
                          "Install gstreamer1.0-plugins-bad (fdkaacenc) or gstreamer1.0-libav (avenc_aac).");

        encoder["bitrate"] = bitrateInBps;
        return encoder;
    }
}
