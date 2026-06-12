// --------------------------------------------------------------
//  Copyright (c) 2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Reflection;
using AudioTransformation.Plugin.CdRipper;
using AudioTransformation.Plugin.CdRipper.Settings;
using AudioTransformation.Plugin.Data.Repository;
using AudioTransformation.Plugin.Encoding;
using AudioTransformation.Plugin.Events;
using AudioTransformation.Plugin.TrackSplitter;
using AudioTransformation.Plugin.TrackSplitter.Actions;
using AudioTransformation.Plugin.TrackSplitter.Services;
using Audora.Core;
using Audora.Core.MessageBus;
using Audora.Infrastructure.Data;
using Audora.Infrastructure.Services;
using Audora.UI;
using Audora.UI.Editors;
using Audora.UI.Extensions;
using Avalonia.Controls.Templates;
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
                "Audora/1.0 (github.com/AudoraMusic/Audora)");
        });

        services
            .AddSingleton<RipperPluginViewModel>(sp => new RipperPluginViewModel(
                sp.GetRequiredService<IDiscService>(),
                sp.GetRequiredService<IEncodingProfileService>(),
                sp.GetRequiredService<IMediaPoolService>(),
                sp.GetRequiredService<IMemoryMessageBus>(),
                sp.GetRequiredService<CdRipperSettings>(),
                sp.GetRequiredService<IEnumerable<IEncodingFormatDescriptor>>(),
                sp.GetRequiredService<Avalonia.Threading.IDispatcher>()))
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

        // Discover and register every IEncodingFormatDescriptor in this assembly.
        // To add a new format: implement IEncodingFormatDescriptor — no other changes needed.
        foreach (var type in DiscoverDescriptorTypes())
        {
            services.AddSingleton(typeof(IEncodingFormatDescriptor), type);
        }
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
        foreach (var type in DiscoverDescriptorTypes())
        {
            var descriptor = (IEncodingFormatDescriptor)Activator.CreateInstance(type)!;
            globalDataTemplates.RegisterTemplate(descriptor.ViewModelType, descriptor.ViewType);
        }
    }

    private static IEnumerable<Type> DiscoverDescriptorTypes()
    {
        return Assembly.GetExecutingAssembly()
            .GetTypes()
            .Where(t => typeof(IEncodingFormatDescriptor).IsAssignableFrom(t)
                        && t is { IsInterface: false, IsAbstract: false });
    }
}