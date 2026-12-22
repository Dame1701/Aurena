// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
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

    /// <summary>
    ///     The line under the wordmark. Start-up leaves it as the tagline — the splash is the app
    ///     introducing itself. Shutting down replaces it with what is happening, because by then the user
    ///     knows perfectly well what the app is and is waiting to be told why it is still here.
    /// </summary>
    public string Subtitle
    {
        get;
        set
        {
            field = value;
            this.RaisePropertyChanged();
        }
    } = "Own your music. Play it anywhere.";

    public string Status
    {
        get;
        set
        {
            field = value;
            this.RaisePropertyChanged();
        }
    } = string.Empty;

    /// <summary>
    ///     Shows the turning ring beside the status line. Start-up leaves it off — the status text changes
    ///     often enough there to be its own proof of life — and shutting down turns it on, where two of the
    ///     three steps show no text change at all and a still splash would read as a hung one.
    /// </summary>
    public bool IsBusy
    {
        get;
        set
        {
            field = value;
            this.RaisePropertyChanged();
        }
    }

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
