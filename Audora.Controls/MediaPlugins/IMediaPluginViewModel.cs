// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System;
using System.Windows.Input;
using Audora.Core.Models;
using Avalonia.Controls;

namespace Audora.Controls.MediaPlugins;

public interface IMediaPluginViewModel
{
    string ViewName { get; }
    
    UserControl View { get; }

    ITrackCollection GetItem(Guid id);
    
    MediaPlugin MediaPluginType { get; }
   
    string? OperationInfo { get; }

    public ICommand ChangeSortModeCommand { get; }

    public ICommand ScanForMediaCommand { get; }
    
    public void PerformSearch(string searchterms);
}