// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using AudioTransformation.Plugin.CdRipper;
using AudioTransformation.Plugin.Data;
using AudioTransformation.Plugin.Encoding;
using AudioTransformation.Plugin.Encoding.Formats.Aac;
using AudioTransformation.Plugin.Encoding.Formats.Aiff;
using AudioTransformation.Plugin.Encoding.Formats.Flac;
using AudioTransformation.Plugin.Encoding.Formats.Mp3;
using AudioTransformation.Plugin.Encoding.Formats.Ogg;
using AudioTransformation.Plugin.Encoding.Formats.Opus;
using AudioTransformation.Plugin.Encoding.Formats.WavPack;
using AudioTransformation.Plugin.Export;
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
        services.AddCollectionExport();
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
            .RegisterTemplate(typeof(AiffSettingsViewModel), typeof(AiffSettingsView))
            .RegisterTemplate(typeof(FlacSettingsViewModel), typeof(FlacSettingsView))
            .RegisterTemplate(typeof(Mp3SettingsViewModel), typeof(Mp3SettingsView))
            .RegisterTemplate(typeof(OggSettingsViewModel), typeof(OggSettingsView))
            .RegisterTemplate(typeof(OpusSettingsViewModel), typeof(OpusSettingsView))
            .RegisterTemplate(typeof(WavPackSettingsViewModel), typeof(WavPackSettingsView));
    }
}