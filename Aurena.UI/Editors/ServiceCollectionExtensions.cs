// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Core;
using Aurena.Core.Configuration;
using Aurena.Core.Equalizer;
using Aurena.Core.MessageBus;
using Aurena.Core.Services;
using Aurena.UI.Common;
using Avalonia.Threading;
using Microsoft.Extensions.DependencyInjection;

namespace Aurena.UI.Editors;

public static class ServiceCollectionExtensions
{
    public static void AddEditors(this IServiceCollection services)
    {
        services.AddSingleton<AudioProcessingEditorViewModel>(sp =>
            new AudioProcessingEditorViewModel(
                sp.GetRequiredService<IMemoryMessageBus>(),
                sp.GetRequiredService<CrossfadeSettings>(),
                sp.GetRequiredService<VuMeterSettings>(),
                sp.GetRequiredService<EqualizerSettings>(),
                sp.GetRequiredService<IEqualizerPresetCatalog>(),
                sp.GetRequiredService<VuMeterViewModel>(),
                sp.GetRequiredService<IDispatcher>()));
        services.AddSingleton<EditorViewModel>(sp => sp.GetRequiredService<AudioProcessingEditorViewModel>());

        services.AddSingleton<MediaPoolsEditorViewModel>(sp =>
            new MediaPoolsEditorViewModel(
                sp.GetRequiredService<IMediaPoolService>()));
        services.AddSingleton<EditorViewModel>(sp => sp.GetRequiredService<MediaPoolsEditorViewModel>());

        services.AddSingleton<SubsonicSettingsViewModel>(sp =>
            new SubsonicSettingsViewModel(
                sp.GetRequiredService<IMemoryMessageBus>(),
                sp.GetRequiredService<SubsonicSettings>()));
        services.AddSingleton<AudioMuseSettingsViewModel>(sp =>
            new AudioMuseSettingsViewModel(
                sp.GetRequiredService<IMemoryMessageBus>(),
                sp.GetRequiredService<AudioMuseSettings>(),
                sp.GetRequiredService<IDispatcher>()));
        services.AddSingleton<RemoteApiSettingsViewModel>(sp =>
            new RemoteApiSettingsViewModel(
                sp.GetRequiredService<IMemoryMessageBus>(),
                sp.GetRequiredService<RemoteApiSettings>(),
                sp.GetRequiredService<IEmailService>()));
        services.AddSingleton<SmtpSettingsViewModel>(sp =>
            new SmtpSettingsViewModel(
                sp.GetRequiredService<IMemoryMessageBus>(),
                sp.GetRequiredService<SmtpSettings>(),
                sp.GetRequiredService<IEmailService>()));
        services.AddSingleton<IndexingSettingsViewModel>(sp =>
            new IndexingSettingsViewModel(
                sp.GetServices<ISearchIndexRebuilder>(),
                sp.GetRequiredService<IMemoryMessageBus>(),
                sp.GetRequiredService<IDispatcher>()));
        services.AddSingleton<SettingsEditorViewModel>(sp =>
            new SettingsEditorViewModel(
                sp.GetRequiredService<SubsonicSettingsViewModel>(),
                sp.GetRequiredService<AudioMuseSettingsViewModel>(),
                sp.GetRequiredService<RemoteApiSettingsViewModel>(),
                sp.GetRequiredService<SmtpSettingsViewModel>(),
                sp.GetRequiredService<IndexingSettingsViewModel>(),
                sp.GetServices<ISettingsSection>()));
        services.AddSingleton<EditorViewModel>(sp => sp.GetRequiredService<SettingsEditorViewModel>());

        services.AddSingleton<ThemesEditorViewModel>();
        services.AddSingleton<EditorViewModel>(sp => sp.GetRequiredService<ThemesEditorViewModel>());
    }
}