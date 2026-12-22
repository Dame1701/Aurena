// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Collections.ObjectModel;
using System.Reactive;
using Aurena.Core.MessageBus;
using Aurena.UI.Common;
using Avalonia.Threading;
using ReactiveUI;
using Serilog;

namespace Aurena.UI.Editors;

/// <summary>
///     Shared base for the networked settings sections (AudioMuse, Assistant, Remote Web, Subsonic) so they
///     all behave identically: an enable switch fronts the section, edits are held until <see cref="SaveCommand" />,
///     and Save both persists the values and runs the section's connection checks in one action. The results
///     surface through <see cref="Checks" /> / <see cref="IsVerifying" />, rendered by the shared
///     <c>ConnectionChecksPanel</c> control. Checks also run automatically on open (<see cref="Initialise" />)
///     and on enable, so an enabled section shows its status without a click.
/// </summary>
/// <remarks>
///     A concrete section supplies only what actually differs: <see cref="Persist" /> (publish its own
///     settings-changed event) and <see cref="PerformChecksAsync" /> (probe an endpoint, or ask a hosted
///     server for its state), plus its <see cref="Category" />. Everything else — the toggle wiring, the
///     save-then-verify flow, the checks collection and its thread-marshalling — lives here once.
/// </remarks>
public abstract class NetworkedSettingsSectionViewModel : ViewModelBase, ISettingsSection
{
    private readonly ReactiveCommand<Unit, Unit> _runChecksCommand;
    private bool _isEnabled;

    protected NetworkedSettingsSectionViewModel(
        bool enabled, IDispatcher? dispatcher = null, IMemoryMessageBus? messageBus = null)
        : base(dispatcher, messageBus)
    {
        _isEnabled = enabled;
        SaveCommand = ReactiveCommand.CreateFromTask(SaveAsync);
        _runChecksCommand = ReactiveCommand.CreateFromTask(RunChecksAsync);
    }

    /// <summary>
    ///     The master switch, bound two-way to the section's <c>ToggleableSection</c>. Toggling off greys out
    ///     the Save button with the rest of the section, so the disabled state is persisted immediately (and
    ///     the stale checks cleared); toggling on runs the checks so the status fills in without a Save.
    /// </summary>
    public bool IsEnabled
    {
        get => _isEnabled;
        set
        {
            this.RaiseAndSetIfChanged(ref _isEnabled, value);
            OnFeatureToggled(value, SaveCommand, () => _runChecksCommand.Execute().Subscribe());
        }
    }

    /// <summary>The connection-check results, newest run replacing the last. Rendered by ConnectionChecksPanel.</summary>
    public ObservableCollection<VerificationCheck> Checks { get; } = [];

    /// <summary>
    ///     True while a check run is in flight — drives the panel's progress bar. Protected so a server
    ///     section can flag its own transient "starting" state from a state-changed handler.
    /// </summary>
    public bool IsVerifying
    {
        get;
        protected set => this.RaiseAndSetIfChanged(ref field, value);
    }

    /// <summary>Persist the edited values, then verify them. The panel's single button.</summary>
    public ReactiveCommand<Unit, Unit> SaveCommand { get; }

    public abstract SettingsSectionCategory Category { get; }

    /// <summary>Run the checks on open while enabled, so the section shows live status without a click.</summary>
    public virtual void Initialise()
    {
        if (_isEnabled)
        {
            _runChecksCommand.Execute().Subscribe();
        }
    }

    /// <summary>Publish this section's settings-changed event carrying the current field values.</summary>
    protected abstract void Persist();

    /// <summary>
    ///     Gather the section's checks via <see cref="AddCheck" />: a client probes its endpoint, a server
    ///     section asks its hosted server for current state (the reply repopulates the checks). Always called
    ///     while enabled; failures should be reported as a failed check rather than thrown.
    /// </summary>
    protected abstract Task PerformChecksAsync();

    /// <summary>Append a result row (marshalled to the UI thread).</summary>
    protected void AddCheck(string label, bool passed, string detail)
        => OnUi(() => Checks.Add(new VerificationCheck(label, passed, detail)));

    /// <summary>Drop all results and stop any progress indication (marshalled to the UI thread).</summary>
    protected void ClearChecks()
        => OnUi(() =>
        {
            Checks.Clear();
            IsVerifying = false;
        });

    private async Task SaveAsync()
    {
        Persist();
        // Disabled: nothing to reach, so clear any stale status instead of probing.
        if (!_isEnabled)
        {
            ClearChecks();
            return;
        }

        await RunChecksAsync();
    }

    private async Task RunChecksAsync()
    {
        await RunOnUi(() => Checks.Clear());
        IsVerifying = true;
        try
        {
            await PerformChecksAsync();
        }
        catch (Exception ex)
        {
            AddCheck("Check failed", false, FriendlyError.Describe(ex));
            Log.Logger.Error(ex, "Settings self-check failed");
        }
        finally
        {
            IsVerifying = false;
        }
    }
}