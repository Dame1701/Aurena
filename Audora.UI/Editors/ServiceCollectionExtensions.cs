// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.UI.Common;
using Microsoft.Extensions.DependencyInjection;

namespace Audora.UI.Editors;

public static class ServiceCollectionExtensions
{
    public static void AddEditors(this IServiceCollection services)
    {
        services.AddSingleton<AudioProcessingEditorViewModel>(sp =>
            new AudioProcessingEditorViewModel(
                sp.GetRequiredService<Audora.Core.MessageBus.IMemoryMessageBus>(),
                sp.GetRequiredService<Audora.Core.Configuration.CrossfadeSettings>(),
                sp.GetRequiredService<Audora.Core.Configuration.VuMeterSettings>(),
                sp.GetRequiredService<VuMeterViewModel>()));
        services.AddSingleton<EditorViewModel>(sp => sp.GetRequiredService<AudioProcessingEditorViewModel>());

        services.AddSingleton<MediaPoolsEditorViewModel>();
        services.AddSingleton<EditorViewModel>(sp => sp.GetRequiredService<MediaPoolsEditorViewModel>());

        services.AddSingleton<SettingsEditorViewModel>(sp =>
            new SettingsEditorViewModel(
                sp.GetRequiredService<Audora.Core.MessageBus.IMemoryMessageBus>(),
                sp.GetRequiredService<Audora.Core.Configuration.VuMeterSettings>()));
        services.AddSingleton<EditorViewModel>(sp => sp.GetRequiredService<SettingsEditorViewModel>());

        services.AddSingleton<ThemesEditorViewModel>();
        services.AddSingleton<EditorViewModel>(sp => sp.GetRequiredService<ThemesEditorViewModel>());
    }
}