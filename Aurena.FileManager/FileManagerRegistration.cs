// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.FileManager.FileExplorer;
using Aurena.UI;
using Aurena.UI.Extensions;
using Avalonia.Controls.Templates;
using Microsoft.Extensions.DependencyInjection;

namespace Aurena.FileManager;

public static class FileManagerRegistration
{
    public static IServiceCollection AddFileManagerServices(this IServiceCollection services)
    {
        services
            .AddSingleton<FileExplorerViewModel>()
            .AddSingleton<FileManagerHostViewModel>()
            .AddSingleton<MediaPluginViewModel>(sp => sp.GetRequiredService<FileManagerHostViewModel>());

        return services;
    }

    public static DataTemplates RegisterFileManagerTemplates(this DataTemplates dataTemplates)
    {
        dataTemplates.RegisterTemplate(typeof(FileManagerHostViewModel), typeof(FileManagerHostView));
        dataTemplates.RegisterTemplate(typeof(FileExplorerViewModel), typeof(FileExplorerView));
        return dataTemplates;
    }
}