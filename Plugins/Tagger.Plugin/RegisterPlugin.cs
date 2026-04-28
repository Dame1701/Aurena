// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Core.MessageBus;
using Audora.UI;
using Audora.UI.Editors;
using Audora.UI.Extensions;
using Avalonia.Controls.Templates;
using JetBrains.Annotations;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Tagger.Plugin.Actions;
using Tagger.Plugin.Data;
using Tagger.Plugin.Editors;
using Tagger.Plugin.Services;
using Tagger.Plugin.Settings;
using Tagger.Plugin.UI;

namespace Tagger.Plugin;

[UsedImplicitly]
public class RegisterPlugin : IPluginRegistration
{
    public void RegisterServices(ServiceCollection services)
    {
        services.AddSingleton<TaggerSettings>(sp =>
        {
            var config = sp.GetRequiredService<IConfiguration>();
            return config.GetSection(TaggerSettings.SectionName).Get<TaggerSettings>() ?? new TaggerSettings();
        });

        services
            .AddDbContext<TaggerContext>()
            .AddSingleton<TaggerHostedService>()
            .AddHostedService<TaggerHostedService>(sp => sp.GetRequiredService<TaggerHostedService>())
            .AddSingleton<FingerprintService>()
            .AddSingleton<TaggerViewModel>()
            .AddSingleton<MediaPluginViewModel>(sp => sp.GetRequiredService<TaggerViewModel>())
            .AddSingleton<FingerprintAlbumAction>()
            .AddSingleton<IAlbumContextAction>(sp => sp.GetRequiredService<FingerprintAlbumAction>())
            .AddSingleton<FingerprintLibraryAction>()
            .AddSingleton<ILibraryScanAction>(sp => sp.GetRequiredService<FingerprintLibraryAction>());

        services.AddSingleton<TaggerSettingsEditorViewModel>(sp =>
            new TaggerSettingsEditorViewModel(
                sp.GetRequiredService<IMemoryMessageBus>(),
                sp.GetRequiredService<TaggerSettings>()));
        services.AddSingleton<EditorViewModel>(sp => sp.GetRequiredService<TaggerSettingsEditorViewModel>());

        services.AddHttpClient("AcoustID");
        services.AddHttpClient("MusicBrainz", client =>
        {
            client.DefaultRequestHeaders.UserAgent.ParseAdd(
                "Audora/1.0 ( https://github.com/AudoraMusic/Audora )");
        });
    }

    public void RegisterDataTemplates(DataTemplates globalDataTemplates)
    {
        globalDataTemplates.RegisterTemplate(typeof(TaggerSettingsEditorViewModel), typeof(TaggerSettingsEditorView));
        globalDataTemplates.RegisterTemplate(typeof(TaggerViewModel), typeof(TaggerView));
    }
}
