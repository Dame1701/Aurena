// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using ReactiveUI;

namespace Audora;

public class SplashWindowViewModel : ReactiveObject
{
    public string Header
    {
        get;
        set
        {
            field = value;
            this.RaisePropertyChanged();
        }
    } = "Loading plugins...";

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