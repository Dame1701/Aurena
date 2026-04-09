// --------------------------------------------------------------
//  Copyright (c) 2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Text.Json;
using Audora.UI;
using Gst;

namespace Ripper.Plugin.Formats.Mp3;

public class Mp3FormatDescriptor : IEncodingFormatDescriptor
{
    public EncodingFormat Format => EncodingFormat.Mp3;
    public string DisplayName => "MP3";
    public string FileExtension => "mp3";
    public Type ViewModelType => typeof(Mp3SettingsViewModel);
    public Type ViewType => typeof(Mp3SettingsView);

    public IFormatSettingsViewModel CreateDefaultViewModel() => new Mp3SettingsViewModel();

    public void PopulateViewModel(IFormatSettingsViewModel vm, string data)
    {
        var settings = string.IsNullOrEmpty(data)
            ? new Mp3ProfileSettings()
            : JsonSerializer.Deserialize<Mp3ProfileSettings>(data) ?? new Mp3ProfileSettings();
        ((Mp3SettingsViewModel)vm).Bitrate = settings.Bitrate;
    }

    public string SerializeViewModel(IFormatSettingsViewModel vm)
    {
        var m = (Mp3SettingsViewModel)vm;
        return JsonSerializer.Serialize(new Mp3ProfileSettings { Bitrate = m.Bitrate });
    }

    public string CreateDefaultData() =>
        JsonSerializer.Serialize(new Mp3ProfileSettings());

    public Element BuildGStreamerEncoder(string data)
    {
        var settings = JsonSerializer.Deserialize<Mp3ProfileSettings>(data) ?? new Mp3ProfileSettings();
        var encoder = ElementFactory.Make("lamemp3enc", "encoder")
                      ?? throw new InvalidOperationException(
                          "GStreamer element 'lamemp3enc' not found. " +
                          "Install gstreamer1.0-plugins-ugly.");
        encoder["bitrate"] = settings.Bitrate;
        return encoder;
    }
}
