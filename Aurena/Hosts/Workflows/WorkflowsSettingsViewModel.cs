// --------------------------------------------------------------
//  Copyright (c) 2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Reactive;
using Aurena.Core.MessageBus;
using Aurena.UI;
using Aurena.UI.Editors;
using ReactiveUI;

namespace Aurena.Hosts.Workflows;

/// <summary>
///     The "Workflows" section of the Settings editor: how much finished-workflow history to keep.
///     <para>
///         Worth being explicit in the UI copy, because the number does two jobs at once — it is what the tab
///         shows <i>and</i> what the database retains. Lowering it deletes records, which is not what a display
///         limit usually implies.
///     </para>
/// </summary>
internal sealed class WorkflowsSettingsViewModel : ViewModelBase, ISettingsSection
{
    private readonly IMemoryMessageBus _messageBus;

    public WorkflowsSettingsViewModel(IMemoryMessageBus messageBus, WorkflowsSettings settings)
    {
        _messageBus = messageBus;
        MaxRecent = settings.MaxRecent;

        ApplyCommand = ReactiveCommand.Create(Apply);
    }

    public ReactiveCommand<Unit, Unit> ApplyCommand { get; }

    public int MaxRecent
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public int MinimumRecent => WorkflowsSettings.MinimumRecent;

    public int MaximumRecent => WorkflowsSettings.MaximumRecent;

    public string Status
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    } = string.Empty;

    public void Initialise()
    {
        // Nothing to refresh on open — the bound value is the setting, and the editor is the only writer.
        Status = string.Empty;
    }

    private void Apply()
    {
        // Clamped rather than rejected: the spinner can be typed into, and silently doing nothing on an
        // out-of-range value is worse than applying the nearest one it will honour.
        var applied = Math.Clamp(MaxRecent, WorkflowsSettings.MinimumRecent, WorkflowsSettings.MaximumRecent);
        if (applied != MaxRecent)
        {
            MaxRecent = applied;
        }

        _messageBus.Publish(new WorkflowsSettingsChangedEvent(applied));
        Status = $"Keeping the {applied} most recent workflows.";
    }
}
