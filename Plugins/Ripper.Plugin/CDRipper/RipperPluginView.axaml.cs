// --------------------------------------------------------------
//  Copyright (c) 2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Reactive.Disposables;
using System.Reactive.Linq;
using Avalonia.Markup.Xaml;
using Avalonia.ReactiveUI;
using ReactiveUI;

namespace Ripper.Plugin.MainView;

public partial class RipperPluginView : ReactiveUserControl<RipperPluginViewModel>
{
    private bool _initialised;
    
    public RipperPluginView()
    {
        InitializeComponent();
        
        this.WhenActivated(disposables =>
        {
            if (_initialised || ViewModel == null)
            {
                return;
            }
            _initialised = true;

            Observable
                .StartAsync(ViewModel.InitialiseAsync)
                .Subscribe(
                    _ => { },
                    ex => Console.WriteLine(ex)
                )
                .DisposeWith(disposables);
        });
    }

    private void InitializeComponent()
    {
        AvaloniaXamlLoader.Load(this);
    }
}