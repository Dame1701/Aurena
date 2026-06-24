// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.UI;
using Aurena.UI.Extensions;
using Avalonia.Controls.Templates;
using JetBrains.Annotations;
using Microsoft.Extensions.DependencyInjection;

namespace Aurena.Remote;

[UsedImplicitly]
public class RegisterPlugin : IPluginRegistration
{
    public void RegisterServices(ServiceCollection services)
    {
        services.AddRemoteApi();
    }

    public void RegisterDataTemplates(DataTemplates globalDataTemplates)
    {
        globalDataTemplates.RegisterTemplate(
            typeof(RemoteApiSettingsViewModel), typeof(RemoteApiSettingsView));
    }
}
