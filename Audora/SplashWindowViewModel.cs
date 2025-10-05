// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using ReactiveUI;

namespace Audora;

public class SplashWindowViewModel : ReactiveObject
{
    private string _status = string.Empty;

    public string Status
    {
        get => _status;
        set
        {
            _status = value;
            this.RaisePropertyChanged();
        }
    }
}