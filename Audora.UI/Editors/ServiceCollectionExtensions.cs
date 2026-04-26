// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Core.Configuration;
using Audora.Core.MessageBus;
using Audora.Core.Services;
using Audora.UI.Common;
using Microsoft.Extensions.DependencyInjection;

namespace Audora.UI.Editors;

public static class ServiceCollectionExtensions
{
    public static void AddEditors(this IServiceCollection services)
    {
        services.AddSingleton<AudioProcessingEditorViewModel>(sp =>
            new AudioProcessingEditorViewModel(
                sp.GetRequiredService<IMemoryMessageBus>(),
                sp.GetRequiredService<CrossfadeSettings>(),
                sp.GetRequiredService<VuMeterSettings>(),
                sp.GetRequiredService<VuMeterViewModel>()));
        services.AddSingleton<EditorViewModel>(sp => sp.GetRequiredService<AudioProcessingEditorViewModel>());

        services.AddSingleton<MediaPoolsEditorViewModel>(sp =>
            new MediaPoolsEditorViewModel(
                sp.GetRequiredService<IMediaPoolService>(),
                sp.GetRequiredService<IEnumerable<ILibraryScanAction>>()));
        services.AddSingleton<EditorViewModel>(sp => sp.GetRequiredService<MediaPoolsEditorViewModel>());

        services.AddSingleton<VuMeterSettingsViewModel>(sp =>
            new VuMeterSettingsViewModel(
                sp.GetRequiredService<IMemoryMessageBus>(),
                sp.GetRequiredService<VuMeterSettings>()));
        services.AddSingleton<SubsonicSettingsViewModel>(sp =>
            new SubsonicSettingsViewModel(
                sp.GetRequiredService<IMemoryMessageBus>(),
                sp.GetRequiredService<SubsonicSettings>()));
        services.AddSingleton<AudioMuseSettingsViewModel>(sp =>
            new AudioMuseSettingsViewModel(
                sp.GetRequiredService<IMemoryMessageBus>(),
                sp.GetRequiredService<AudioMuseSettings>()));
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
        services.AddSingleton<SettingsEditorViewModel>(sp =>
            new SettingsEditorViewModel(
                sp.GetRequiredService<VuMeterSettingsViewModel>(),
                sp.GetRequiredService<SubsonicSettingsViewModel>(),
                sp.GetRequiredService<AudioMuseSettingsViewModel>(),
                sp.GetRequiredService<RemoteApiSettingsViewModel>(),
                sp.GetRequiredService<SmtpSettingsViewModel>()));
        services.AddSingleton<EditorViewModel>(sp => sp.GetRequiredService<SettingsEditorViewModel>());

        services.AddSingleton<ThemesEditorViewModel>();
        services.AddSingleton<EditorViewModel>(sp => sp.GetRequiredService<ThemesEditorViewModel>());
    }
}