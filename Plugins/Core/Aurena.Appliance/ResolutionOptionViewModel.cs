// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System;
using System.Reactive;
using System.Threading.Tasks;
using ReactiveUI;

namespace Aurena.Appliance;

// One resolution button in the kiosk system menu. Disabled (via SelectCommand canExecute) when the
// connected screen doesn't support the tier; highlighted when it is the active mode.
internal sealed class ResolutionOptionViewModel : ReactiveObject
{
    private bool _isCurrent;
    private bool _isSupported;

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
        get => _isSupported;
        set => this.RaiseAndSetIfChanged(ref _isSupported, value);
    }

    public bool IsCurrent
    {
        get => _isCurrent;
        set => this.RaiseAndSetIfChanged(ref _isCurrent, value);
    }

    public ReactiveCommand<Unit, Unit> SelectCommand { get; }
}