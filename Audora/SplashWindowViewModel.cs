// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using ReactiveUI;

namespace Audora;

public class SplashWindowViewModel : ReactiveObject
{
    public string Status
    {
        get;
        set
        {
            field = value;
            this.RaisePropertyChanged();
        }
    } = string.Empty;
}