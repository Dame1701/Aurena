// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Reactive;
using Aurena.UI;
using ReactiveUI;

namespace Kiosk.Plugin;

// One resolution button in the kiosk system menu. Disabled (via SelectCommand canExecute) when the
// connected screen doesn't support the tier; highlighted when it is the active mode.
internal sealed class ResolutionOptionViewModel : ViewModelBase
{

    public ResolutionOptionViewModel(ResolutionTier tier, string label, Func<ResolutionTier, Task> apply)
    {
        Tier = tier;
        Label = label;
        SelectCommand = ReactiveCommand.CreateFromTask(
            () => apply(tier),
            this.WhenAnyValue(x => x.IsSupported));
    }

    public ResolutionTier Tier { get; }
    public string Label { get; }

    public bool IsSupported
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public bool IsCurrent
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public ReactiveCommand<Unit, Unit> SelectCommand { get; }
}