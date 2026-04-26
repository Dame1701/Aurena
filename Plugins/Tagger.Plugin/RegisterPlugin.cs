// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.UI;
using Avalonia.Controls.Templates;
using JetBrains.Annotations;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Tagger.Plugin.Actions;
using Tagger.Plugin.Data;
using Tagger.Plugin.Services;
using Tagger.Plugin.Settings;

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
            .AddScoped<FingerprintService>()
            .AddSingleton<FingerprintAlbumAction>()
            .AddSingleton<IAlbumContextAction>(sp => sp.GetRequiredService<FingerprintAlbumAction>())
            .AddSingleton<FingerprintLibraryAction>()
            .AddSingleton<ILibraryScanAction>(sp => sp.GetRequiredService<FingerprintLibraryAction>());

        services.AddHttpClient("AcoustID");
        services.AddHttpClient("MusicBrainz", client =>
        {
            client.DefaultRequestHeaders.UserAgent.ParseAdd(
                "Audora/1.0 (github.com/AudoraMusic/Audora)");
        });
    }

    public void RegisterDataTemplates(DataTemplates globalDataTemplates)
    {
    }
}
