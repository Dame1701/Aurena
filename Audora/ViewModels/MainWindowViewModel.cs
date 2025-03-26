// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Collections.Generic;
using Avalonia.Controls;
using ReactiveUI;

namespace Audora.ViewModels;

public class MainWindowViewModel(
    PlayerTransportViewModel playerTransportViewModel, 
    PlaylistsEditorViewModel playlistEditorViewModel,
    MediaPluginsViewModel mediaPluginsViewModel) : ReactiveObject
{
    private readonly Dictionary<MediaPlugin, IMediaPluginViewModel> _availableEditors = new();
    
    public PlayerTransportViewModel PlayerTransportViewModel { get; } = playerTransportViewModel;
    
    public UserControl SelectedEditorView { get; }
    
    public PlaylistsEditorViewModel PlaylistsEditorViewModel { get; } = playlistEditorViewModel;
    
    public MediaPluginsViewModel MediaPluginsViewModel { get; } = mediaPluginsViewModel;
}