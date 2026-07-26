// --------------------------------------------------------------
//  Copyright (c) 2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using AudioTransformation.Plugin.Encoding.Formats.Aac;
using AudioTransformation.Plugin.Encoding.Formats.Flac;
using AudioTransformation.Plugin.Encoding.Formats.Mp3;
using AudioTransformation.Plugin.Encoding.Formats.Ogg;
using AudioTransformation.Plugin.Workflow;
using Aurena.UI;
using Aurena.UI.Editors;
using Aurena.Workflow.Abstractions;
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
            // The shared audio encoder + the workflow encode node that wraps it (§12.3).
            .AddSingleton<IAudioEncoder, GStreamerAudioEncoder>()
            .AddSingleton<IWorkflowNodeRegistration, EncodeNodeRegistration>();

        AddEncodingFormats(services);
    }

    // Register every IEncodingFormatDescriptor explicitly (alphabetical) so the
    // trimmer/AOT can see each concrete type. Add a new format here when you implement one.
    private static void AddEncodingFormats(IServiceCollection services)
    {
        services.AddSingleton<IEncodingFormatDescriptor, AacFormatDescriptor>();
        services.AddSingleton<IEncodingFormatDescriptor, FlacFormatDescriptor>();
        services.AddSingleton<IEncodingFormatDescriptor, Mp3FormatDescriptor>();
        services.AddSingleton<IEncodingFormatDescriptor, OggFormatDescriptor>();
    }
}