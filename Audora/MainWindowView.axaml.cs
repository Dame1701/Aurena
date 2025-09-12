// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System;
using Audora.Controls.Editors;
using Audora.ViewModels.Editors;
using Avalonia.Controls;
using Avalonia.Markup.Xaml.Templates;
using Microsoft.Extensions.DependencyInjection;

namespace Audora;

public partial class MainWindowView : Window
{
    private readonly IServiceProvider _serviceProvider;

    public MainWindowView(IServiceProvider serviceProvider)
    {
        _serviceProvider = serviceProvider;
        InitializeComponent();
        RegisterDataTemplates();
    }
    
    private void RegisterDataTemplates()
    {
        RegisterTemplate<SettingsEditorViewModel, SettingsEditorView>();
        RegisterTemplate<AudioProcessingEditorViewModel, AudioProcessingEditorView>();
        RegisterTemplate<MediaPoolsEditorViewModel, MediaPoolsEditorView>();
        RegisterTemplate<PlaylistsEditorViewModel, PlaylistsEditorView>();
    }
    
    private void RegisterTemplate<TViewModel, TView>()
        where TView : Control
    {
        DataTemplates.Add(new DataTemplate
        {
            DataType = typeof(TViewModel),
            Build = _ => _serviceProvider.GetRequiredService<TView>()
        });
    }
}