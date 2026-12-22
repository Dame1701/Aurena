// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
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
///     <para>The section auto-saves: editing the limit persists on change, with no Apply button.</para>
/// </summary>
internal sealed class WorkflowsSettingsViewModel : ViewModelBase, ISettingsSection
{
    private readonly bool _loaded;
    private readonly IMemoryMessageBus _messageBus;

    public WorkflowsSettingsViewModel(IMemoryMessageBus messageBus, WorkflowsSettings settings)
    {
        _messageBus = messageBus;
        MaxRecent = settings.MaxRecent;
        _loaded = true;
    }

    public int MaxRecent
    {
        get;
        // Clamped rather than rejected: the spinner can be typed into, and silently doing nothing on an
        // out-of-range value is worse than applying the nearest one it will honour. The clamped value is what
        // both the control shows and the persisted event carries.
        set
        {
            var clamped = Math.Clamp(value, WorkflowsSettings.MinimumRecent, WorkflowsSettings.MaximumRecent);
            this.RaiseAndSetIfChanged(ref field, clamped);
            Persist();
        }
    }

    public int MinimumRecent => WorkflowsSettings.MinimumRecent;

    public int MaximumRecent => WorkflowsSettings.MaximumRecent;

    public SettingsSectionCategory Category => SettingsSectionCategory.Automation;

    public void Initialise()
    {
        // Nothing to refresh on open — the bound value is the setting, and the editor is the only writer.
    }

    private void Persist()
    {
        // Nothing to save while the constructor is still seeding the stored value.
        if (!_loaded)
        {
            return;
        }

        _messageBus.Publish(new WorkflowsSettingsChangedEvent(MaxRecent));
    }
}