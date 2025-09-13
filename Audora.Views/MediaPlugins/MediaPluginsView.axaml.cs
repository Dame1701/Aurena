// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.ViewModels.MediaPlugins;
using Avalonia.Controls;
using Microsoft.Extensions.DependencyInjection;

namespace Audora.Views.MediaPlugins;

public partial class MediaPluginsView : UserControl
{
    public MediaPluginsView()
    {
        InitializeComponent();
        
        RegisterPluginDataTemplates();
    }
    
    private void RegisterPluginDataTemplates()
    {
        DataTemplates.RegisterTemplate(typeof(PlaylistsPluginViewModel), typeof(PlaylistsPluginView));
    }
}