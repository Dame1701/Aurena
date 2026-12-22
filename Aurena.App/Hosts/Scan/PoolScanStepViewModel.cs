// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.UI.Icons;
using ReactiveUI;

namespace Aurena.Hosts.Scan;

// One contributed post-scan step's per-pool toggle in the Scan tab — the artwork sweep, for one. Rendered
// generically from the contributor's PostScanStepDescriptor (the host never names the feature), to the right
// of the file-scan and loudness toggles. Its own breathing pulse (IsActive) shows when that step is running
// for this pool, the way the file-scan and loudness toggles do for their phases.
internal sealed class PoolScanStepViewModel(string id, IconDescriptor icon, string label, bool defaultOn, bool isEnabled)
    : ReactiveObject
{
    // The step's stable id (the contributor's descriptor id) — the persistence key for this pool's choice and
    // the tag a per-pool step-started signal carries, so the hub can route breathing to the right toggle.
    public string Id { get; } = id;

    public IconDescriptor Icon { get; } = icon;

    // The toggle's tooltip / accessible label.
    public string Label { get; } = label;

    // The step's default on/off — restored when the pool is re-included after being deselected, so a default-on
    // step (artwork) comes back with the file scan rather than staying off.
    public bool DefaultOn { get; } = defaultOn;

    public bool IsEnabled
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    } = isEnabled;

    // True while this step is the one running for its pool right now — drives the toggle's breathing pulse.
    public bool IsActive
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }
}