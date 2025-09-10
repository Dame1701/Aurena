// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Windows.Input;
using Audora.Core.Models;
using Avalonia.Controls;
using Material.Icons;

namespace Audora.Controls.MediaPlugins;

public interface IMediaPluginViewModel
{
    MaterialIconKind Icon { get; }
    
    string FriendlyName { get; }

    string PluginName { get; }

    bool IsSelected { get; set; }
    
    UserControl View { get; }

    ITrackCollection GetItem(Guid id);
    
    MediaPlugin MediaPluginType { get; }
   
    string? OperationInfo { get; }

    public ICommand ChangeSortModeCommand { get; }

    public ICommand ScanForMediaCommand { get; }
    
    public void PerformSearch(string searchTerms);
}