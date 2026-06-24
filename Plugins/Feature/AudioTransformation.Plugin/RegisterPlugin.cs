// --------------------------------------------------------------
//  Copyright (c) 2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using AudioTransformation.Plugin.CdRipper;
using AudioTransformation.Plugin.Data;
using AudioTransformation.Plugin.Encoding;
using AudioTransformation.Plugin.Encoding.Formats.Aac;
using AudioTransformation.Plugin.Encoding.Formats.Flac;
using AudioTransformation.Plugin.Encoding.Formats.Mp3;
using AudioTransformation.Plugin.Encoding.Formats.Ogg;
using AudioTransformation.Plugin.TrackSplitter;
using Aurena.Plugins.Abstractions;
using Aurena.UI;
using Aurena.UI.Extensions;
using Avalonia.Controls.Templates;
using JetBrains.Annotations;
using Microsoft.Extensions.DependencyInjection;

namespace AudioTransformation.Plugin;

[UsedImplicitly]
public class RegisterPlugin : IPluginRegistration, IPluginViewRegistration
{
    public void RegisterServices(IServiceCollection services)
    {
        services.AddDataServices();
        services.AddEncodingServices();
        services.AddCdRipperServices();
        services.AddTrackSplitterServices();
    }

    public void RegisterDataTemplates(DataTemplates globalDataTemplates)
    {
        globalDataTemplates
            .RegisterTemplate(typeof(RipperPluginViewModel), typeof(RipperPluginView))
            .RegisterTemplate(typeof(TrackSplitterPluginViewModel), typeof(TrackSplitterPluginView))
            .RegisterTemplate(typeof(EncodingProfilesEditorViewModel), typeof(EncodingProfilesEditorView))
            .RegisterTemplate(typeof(CdRipperSettingsEditorViewModel), typeof(CdRipperSettingsEditorView));

        // Register each format's settings View for its settings ViewModel type so that
        // ContentControl in the editor resolves the right view automatically.
        globalDataTemplates
            .RegisterTemplate(typeof(AacSettingsViewModel), typeof(AacSettingsView))
            .RegisterTemplate(typeof(FlacSettingsViewModel), typeof(FlacSettingsView))
            .RegisterTemplate(typeof(Mp3SettingsViewModel), typeof(Mp3SettingsView))
            .RegisterTemplate(typeof(OggSettingsViewModel), typeof(OggSettingsView));
    }

    // Register every IEncodingFormatDescriptor explicitly (alphabetical) so the
    // trimmer/AOT can see each concrete type. Add a new format here when you implement one.
    private static void RegisterEncodingFormats(IServiceCollection services)
    {
        services.AddSingleton<IEncodingFormatDescriptor, AacFormatDescriptor>();
        services.AddSingleton<IEncodingFormatDescriptor, FlacFormatDescriptor>();
        services.AddSingleton<IEncodingFormatDescriptor, Mp3FormatDescriptor>();
        services.AddSingleton<IEncodingFormatDescriptor, OggFormatDescriptor>();
    }
}