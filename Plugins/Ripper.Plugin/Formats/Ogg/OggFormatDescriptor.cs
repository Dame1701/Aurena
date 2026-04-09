// --------------------------------------------------------------
//  Copyright (c) 2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Text.Json;
using Audora.UI;
using Gst;

namespace Ripper.Plugin.Formats.Ogg;

public class OggFormatDescriptor : IEncodingFormatDescriptor
{
    public EncodingFormat Format => EncodingFormat.Ogg;
    public string DisplayName => "OGG Vorbis";
    public string FileExtension => "ogg";
    public Type ViewModelType => typeof(OggSettingsViewModel);
    public Type ViewType => typeof(OggSettingsView);

    public IFormatSettingsViewModel CreateDefaultViewModel() => new OggSettingsViewModel();

    public void PopulateViewModel(IFormatSettingsViewModel vm, string data)
    {
        var settings = string.IsNullOrEmpty(data)
            ? new OggProfileSettings()
            : JsonSerializer.Deserialize<OggProfileSettings>(data) ?? new OggProfileSettings();
        ((OggSettingsViewModel)vm).Quality = settings.Quality;
    }

    public string SerializeViewModel(IFormatSettingsViewModel vm)
    {
        var o = (OggSettingsViewModel)vm;
        return JsonSerializer.Serialize(new OggProfileSettings { Quality = o.Quality });
    }

    public string CreateDefaultData() =>
        JsonSerializer.Serialize(new OggProfileSettings());

    public Element BuildGStreamerEncoder(string data)
    {
        var settings = JsonSerializer.Deserialize<OggProfileSettings>(data) ?? new OggProfileSettings();

        var vorbisenc = ElementFactory.Make("vorbisenc", "vorbisenc")
                        ?? throw new InvalidOperationException(
                            "GStreamer element 'vorbisenc' not found. " +
                            "Install gstreamer1.0-plugins-base.");
        var oggmux = ElementFactory.Make("oggmux", "oggmux")
                     ?? throw new InvalidOperationException(
                         "GStreamer element 'oggmux' not found. " +
                         "Install gstreamer1.0-plugins-base.");

        // Map quality 0–10 → vorbisenc quality 0.0–1.0
        vorbisenc["quality"] = (float)settings.Quality / 10.0f;

        var bin = new Bin("encoder");
        bin.Add(vorbisenc, oggmux);
        vorbisenc.Link(oggmux);

        bin.AddPad(new GhostPad("sink", vorbisenc.GetStaticPad("sink")));
        bin.AddPad(new GhostPad("src", oggmux.GetStaticPad("src")));

        return bin;
    }
}
