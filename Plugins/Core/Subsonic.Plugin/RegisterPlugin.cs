// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Plugins.Abstractions;
using Aurena.UI;
using Aurena.UI.Extensions;
using Avalonia.Controls.Templates;
using JetBrains.Annotations;
using Microsoft.Extensions.DependencyInjection;

namespace Subsonic.Plugin;

[UsedImplicitly]
public class RegisterPlugin : IPluginRegistration, IPluginViewRegistration
{
    public void RegisterServices(IServiceCollection services)
    {
        services.AddSubsonicServer();
    }

    public void RegisterDataTemplates(DataTemplates globalDataTemplates)
    {
        globalDataTemplates.RegisterTemplate(
            typeof(SubsonicSettingsViewModel), typeof(SubsonicServerSettingsView));
    }
}