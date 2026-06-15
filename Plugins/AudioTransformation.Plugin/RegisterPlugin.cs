// --------------------------------------------------------------
//  Copyright (c) 2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using AudioTransformation.Plugin.CdRipper;
using AudioTransformation.Plugin.CdRipper.Settings;
using AudioTransformation.Plugin.Data.Repository;
using AudioTransformation.Plugin.Encoding;
using AudioTransformation.Plugin.Encoding.Formats.Aac;
using AudioTransformation.Plugin.Encoding.Formats.Flac;
using AudioTransformation.Plugin.Encoding.Formats.Mp3;
using AudioTransformation.Plugin.Encoding.Formats.Ogg;
using AudioTransformation.Plugin.Events;
using AudioTransformation.Plugin.TrackSplitter;
using AudioTransformation.Plugin.TrackSplitter.Actions;
using AudioTransformation.Plugin.TrackSplitter.Services;
using Aurena.Core;
using Aurena.Core.MessageBus;
using Aurena.Core.Services.RateLimiting;
using Aurena.Infrastructure.Data;
using Aurena.Infrastructure.Services;
using Aurena.UI;
using Aurena.UI.Editors;
using Aurena.UI.Extensions;
using Avalonia.Controls.Templates;
using Avalonia.Threading;
using JetBrains.Annotations;
using Microsoft.Extensions.DependencyInjection;

namespace AudioTransformation.Plugin;

[UsedImplicitly]
public class RegisterPlugin : IPluginRegistration
{
    public void RegisterServices(ServiceCollection services)
    {
        services.AddPluginSettings<CdRipperSettings>(CdRipperSettings.SectionName);
        services.AddSettingsPersistence<CdRipperSettingsChangedEvent>(CdRipperSettings.SectionName, (e, s) =>
        {
            s["Device"] = e.Device;
            s["ParanoiaMode"] = e.ParanoiaMode.ToString();
        });

        services.AddHttpClient<IDiscService, LinuxDiscService>(client =>
        {
            // MusicBrainz requires an informative User-Agent
            client.DefaultRequestHeaders.UserAgent.ParseAdd(
                "Aurena/1.0 (github.com/AurenaMusic/Aurena)");
        });

        // Share MusicBrainz's 1 req/sec budget with every other caller (e.g. Album metadata/artwork).
        services.AddRateLimiter(WellKnownRateLimits.MusicBrainz);

        services
            .AddSingleton<RipperPluginViewModel>(sp => new RipperPluginViewModel(
                sp.GetRequiredService<IDiscService>(),
                sp.GetRequiredService<IEncodingProfileService>(),
                sp.GetRequiredService<IMediaPoolService>(),
                sp.GetRequiredService<IMemoryMessageBus>(),
                sp.GetRequiredService<CdRipperSettings>(),
                sp.GetRequiredService<IEnumerable<IEncodingFormatDescriptor>>(),
                sp.GetRequiredService<IDispatcher>()))
            .AddSingleton<MediaPluginViewModel>(sp => sp.GetRequiredService<RipperPluginViewModel>());

        services
            .AddSingleton<SilenceDetectionService>()
            .AddSingleton<TrackExtractionService>()
            .AddSingleton<TrackPreviewService>()
            .AddSingleton<TrackSplitterViewModel>()
            .AddSingleton<TrackSplitterPluginViewModel>()
            .AddSingleton<MediaPluginViewModel>(sp => sp.GetRequiredService<TrackSplitterPluginViewModel>())
            .AddSingleton<ITrackContextAction>(sp => new ExtractTracksAction(
                sp.GetRequiredService<TrackSplitterViewModel>(),
                sp.GetRequiredService<IMediaPoolService>(),
                sp.GetRequiredService<IMemoryMessageBus>()));

        services
            .AddDbContext<EncodingProfileContext>()
            .AddUnitOfWork<EncodingProfileContext>()
            .AddSingleton<RipperHostedService>()
            .AddHostedService<RipperHostedService>(sp => sp.GetRequiredService<RipperHostedService>())
            .AddScoped<EncodingProfileRepository>()
            .AddSingleton<EncodingProfileService>()
            .AddSingleton<IEncodingProfileService>(sp => sp.GetRequiredService<EncodingProfileService>())
            .AddSingleton<EncodingProfilesEditorViewModel>()
            .AddSingleton<EditorViewModel>(sp => sp.GetRequiredService<EncodingProfilesEditorViewModel>());

        services.AddSingleton<CdRipperSettingsEditorViewModel>(sp =>
            new CdRipperSettingsEditorViewModel(
                sp.GetRequiredService<IDiscService>(),
                sp.GetRequiredService<CdRipperSettings>(),
                sp.GetRequiredService<IMemoryMessageBus>()));
        services.AddSingleton<EditorViewModel>(sp => sp.GetRequiredService<CdRipperSettingsEditorViewModel>());

        RegisterEncodingFormats(services);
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
    private static void RegisterEncodingFormats(ServiceCollection services)
    {
        services.AddSingleton<IEncodingFormatDescriptor, AacFormatDescriptor>();
        services.AddSingleton<IEncodingFormatDescriptor, FlacFormatDescriptor>();
        services.AddSingleton<IEncodingFormatDescriptor, Mp3FormatDescriptor>();
        services.AddSingleton<IEncodingFormatDescriptor, OggFormatDescriptor>();
    }
}