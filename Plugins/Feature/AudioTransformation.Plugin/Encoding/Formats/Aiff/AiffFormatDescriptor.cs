// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Text.Json;
using Gst;

namespace AudioTransformation.Plugin.Encoding.Formats.Aiff;

internal class AiffFormatDescriptor : IEncodingFormatDescriptor
{
    public EncodingFormat Format => EncodingFormat.Aiff;
    public string DisplayName => "AIFF";
    public string FileExtension => "aiff";
    public string StreamingContentType => "audio/aiff";

    public IFormatSettingsViewModel CreateDefaultViewModel()
        => new AiffSettingsViewModel();

    public void PopulateViewModel(IFormatSettingsViewModel vm, string data)
    {
        var settings = string.IsNullOrEmpty(data)
            ? new AiffProfileSettings()
            : JsonSerializer.Deserialize(data, EncodingJsonContext.Default.AiffProfileSettings) ??
              new AiffProfileSettings();
        var a = (AiffSettingsViewModel)vm;
        a.BitsPerSample = settings.BitsPerSample;
    }

    public string SerializeViewModel(IFormatSettingsViewModel vm)
    {
        var a = (AiffSettingsViewModel)vm;
        return JsonSerializer.Serialize(new AiffProfileSettings
        {
            BitsPerSample = a.BitsPerSample
        }, EncodingJsonContext.Default.AiffProfileSettings);
    }

    public string CreateDefaultData()
        => JsonSerializer.Serialize(new AiffProfileSettings(), EncodingJsonContext.Default.AiffProfileSettings);

    // AIFF has no encoder, only a muxer: the samples go in uncompressed, so "encoding" to AIFF is writing a
    // header round raw PCM. The capsfilter is what makes the width a setting — aiffmux accepts S8/S16BE/S24BE/
    // S32BE and would otherwise take whatever the shared audioconvert upstream happened to negotiate.
    //
    // Big-endian is not a choice: AIFF is an IFF format and stores its samples the other way round from WAV.
    // Naming the LE spelling here produces a pipeline that will not link at all.
    public Element BuildGStreamerEncoder(string data)
    {
        var settings = JsonSerializer.Deserialize(data, EncodingJsonContext.Default.AiffProfileSettings) ??
                       new AiffProfileSettings();

        var capsfilter = ElementFactory.Make("capsfilter", "width")
                         ?? throw new InvalidOperationException(
                             "GStreamer element 'capsfilter' not found.");
        var aiffmux = ElementFactory.Make("aiffmux", "aiffmux")
                      ?? throw new InvalidOperationException(
                          "GStreamer element 'aiffmux' not found. " +
                          "Install gstreamer1.0-plugins-bad.");

        capsfilter["caps"] = Caps.FromString(
            $"audio/x-raw,format={(settings.BitsPerSample == 24 ? "S24BE" : "S16BE")}");

        var bin = new Bin("encoder");
        bin.Add(capsfilter, aiffmux);

        if (!capsfilter.Link(aiffmux))
        {
            throw new InvalidOperationException("Failed to link capsfilter → aiffmux.");
        }

        bin.AddPad(new GhostPad("sink", capsfilter.GetStaticPad("sink")));
        bin.AddPad(new GhostPad("src", aiffmux.GetStaticPad("src")));

        return bin;
    }
}
