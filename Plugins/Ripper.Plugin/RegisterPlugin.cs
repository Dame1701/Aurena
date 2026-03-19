// --------------------------------------------------------------
//  Copyright (c) 2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.UI;
using Audora.UI.Extensions;
using Avalonia.Controls.Templates;
using JetBrains.Annotations;
using Microsoft.Extensions.DependencyInjection;
using Ripper.Plugin.MainView;
using Ripper.Plugin.Services;

namespace Ripper.Plugin;

[UsedImplicitly]
public class RegisterPlugin : IPluginRegistration
{
    public void RegisterServices(ServiceCollection services)
    {
        services.AddHttpClient<IDiscService, LinuxDiscService>(client =>
        {
            // MusicBrainz requires an informative User-Agent
            client.DefaultRequestHeaders.UserAgent.ParseAdd(
                "Audora/1.0 (github.com/AudoraMusic/Audora)");
        });

        services
            .AddSingleton<RipperPluginViewModel>()
            .AddSingleton<MediaPluginViewModel>(sp => sp.GetRequiredService<RipperPluginViewModel>());
    }

    public void RegisterDataTemplates(DataTemplates globalDataTemplates)
    {
        globalDataTemplates.RegisterTemplate(typeof(RipperPluginViewModel), typeof(RipperPluginView));
    }
}
