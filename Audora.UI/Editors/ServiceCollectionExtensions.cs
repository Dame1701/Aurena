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

        services.AddSingleton<MediaPoolsEditorViewModel>();
        services.AddSingleton<EditorViewModel>(sp => sp.GetRequiredService<MediaPoolsEditorViewModel>());

        services.AddSingleton<SettingsEditorViewModel>(sp =>
            new SettingsEditorViewModel(
                sp.GetRequiredService<IMemoryMessageBus>(),
                sp.GetRequiredService<VuMeterSettings>(),
                sp.GetRequiredService<SubsonicSettings>(),
                sp.GetRequiredService<AudioMuseSettings>(),
                sp.GetRequiredService<RemoteApiSettings>(),
                sp.GetRequiredService<SmtpSettings>(),
                sp.GetRequiredService<IEmailService>()));
        services.AddSingleton<EditorViewModel>(sp => sp.GetRequiredService<SettingsEditorViewModel>());

        services.AddSingleton<ThemesEditorViewModel>();
        services.AddSingleton<EditorViewModel>(sp => sp.GetRequiredService<ThemesEditorViewModel>());
    }
}