// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.ViewModels;
using Audora.ViewModels.Common;
using Audora.ViewModels.Editors;
using ReactiveUI;

namespace Audora;

public class MainWindowViewModel(
    PlayerTransportViewModel playerTransportViewModel,
    MediaPluginsHostViewModel mediaPluginsHostViewModel,
    EditorsHostViewModel editorsHostViewModel) : ReactiveObject
{
    public PlayerTransportViewModel PlayerTransportViewModel { get; } = playerTransportViewModel;

    public EditorsHostViewModel EditorsHostViewModel { get; } = editorsHostViewModel;
    
    public MediaPluginsHostViewModel MediaPluginsHostViewModel { get; } = mediaPluginsHostViewModel;
}