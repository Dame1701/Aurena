// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Core.Configuration;
using Audora.Core.MessageBus;
using Audora.UI.Common;
using Audora.UI.Editors.Remote;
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
                sp.GetRequiredService<AudioMuseSettings>()));
        services.AddSingleton<EditorViewModel>(sp => sp.GetRequiredService<SettingsEditorViewModel>());

        services.AddSingleton<ThemesEditorViewModel>();
        services.AddSingleton<EditorViewModel>(sp => sp.GetRequiredService<ThemesEditorViewModel>());

        services.AddSingleton<RemoteApiEditorViewModel>(sp =>
            new RemoteApiEditorViewModel(
                sp.GetRequiredService<IMemoryMessageBus>(),
                sp.GetRequiredService<RemoteApiSettings>()));
        services.AddSingleton<EditorViewModel>(sp => sp.GetRequiredService<RemoteApiEditorViewModel>());
    }
}