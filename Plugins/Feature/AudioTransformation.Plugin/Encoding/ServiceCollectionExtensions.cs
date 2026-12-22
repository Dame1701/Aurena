// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using AudioTransformation.Plugin.Encoding.Formats.Aac;
using AudioTransformation.Plugin.Encoding.Formats.Aiff;
using AudioTransformation.Plugin.Encoding.Formats.Flac;
using AudioTransformation.Plugin.Encoding.Formats.Mp3;
using AudioTransformation.Plugin.Encoding.Formats.Ogg;
using AudioTransformation.Plugin.Encoding.Formats.Opus;
using AudioTransformation.Plugin.Encoding.Formats.WavPack;
using Aurena.Core.Streaming;
using Aurena.UI.Editors;
using Microsoft.Extensions.DependencyInjection;

namespace AudioTransformation.Plugin.Encoding;

internal static class ServiceCollectionExtensions
{
    public static void AddEncodingServices(this IServiceCollection services)
    {
        services
            .AddSingleton<EncodingProfileService>()
            .AddSingleton<IEncodingProfileService>(sp => sp.GetRequiredService<EncodingProfileService>())
            .AddSingleton<EncodingProfilesEditorViewModel>()
            .AddSingleton<EditorViewModel>(sp => sp.GetRequiredService<EncodingProfilesEditorViewModel>())
            // The shared audio encoder the workflow encode node wraps (§12.3).
            .AddSingleton<IAudioEncoder, GStreamerAudioEncoder>()
            // The Core streaming seam: lets the Subsonic server transcode on the fly to a chosen profile,
            // without either plugin referencing the other. Absent plugin ⇒ absent seam ⇒ stream passthrough.
            .AddSingleton<IStreamTranscoder, AudioStreamTranscoder>();

        AddEncodingFormats(services);
    }

    // Register every IEncodingFormatDescriptor explicitly (alphabetical) so the
    // trimmer/AOT can see each concrete type. Add a new format here when you implement one.
    private static void AddEncodingFormats(IServiceCollection services)
    {
        services.AddSingleton<IEncodingFormatDescriptor, AacFormatDescriptor>();
        services.AddSingleton<IEncodingFormatDescriptor, AiffFormatDescriptor>();
        services.AddSingleton<IEncodingFormatDescriptor, FlacFormatDescriptor>();
        services.AddSingleton<IEncodingFormatDescriptor, Mp3FormatDescriptor>();
        services.AddSingleton<IEncodingFormatDescriptor, OggFormatDescriptor>();
        services.AddSingleton<IEncodingFormatDescriptor, OpusFormatDescriptor>();
        services.AddSingleton<IEncodingFormatDescriptor, WavPackFormatDescriptor>();
    }
}