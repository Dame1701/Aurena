// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using ReactiveUI;

namespace Audora;

public class SplashWindowViewModel : ReactiveObject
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