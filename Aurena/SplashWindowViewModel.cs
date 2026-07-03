// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.UI;
using ReactiveUI;

namespace Aurena;

public class SplashWindowViewModel : ViewModelBase
{
    public string Version
    {
        get;
        set
        {
            field = value;
            this.RaisePropertyChanged();
        }
    } = string.Empty;

    public string Status
    {
        get;
        set
        {
            field = value;
            this.RaisePropertyChanged();
        }
    } = string.Empty;

    public double Opacity
    {
        get;
        set
        {
            field = value;
            this.RaisePropertyChanged();
        }
    } = 0;
}