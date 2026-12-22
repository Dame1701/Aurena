// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Collections.ObjectModel;
using System.Reactive.Linq;
using System.Windows.Input;
using Aurena.Core.Events;
using Aurena.Core.MessageBus;
using Aurena.UI;
using Aurena.UI.Editors;
using Aurena.UI.Icons;
using Avalonia.Threading;
using IconPacks.Avalonia.PhosphorIcons;
using Microsoft.Extensions.Configuration;
using ReactiveUI;

namespace Aurena;

public class EditorsHostViewModel : ViewModelBase
{
    // The tab-order string is a plain comma-separated list of editor names. A lone '|' entry isn't an editor —
    // it's a divider marker that opens a new bottom cluster at the next editor (see ParseClusterStarts).
    private const string ClusterDivider = "|";
    private const StringSplitOptions TabOrderSplitOptions = StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries;

    private readonly ObservableAsPropertyHelper<IconDescriptor> _collapseIcon;

    private readonly IMemoryMessageBus _messageBus;
    private readonly ObservableAsPropertyHelper<double> _selectedEditorMinWidth;
    private readonly ObservableAsPropertyHelper<bool> _selectedEditorResizable;

    public EditorsHostViewModel(
        IConfiguration configuration,
        IMemoryMessageBus messageBus,
        IDispatcher dispatcher,
        ISkinService skinService,
        IEnumerable<EditorViewModel> editors)
        : base(dispatcher)
    {
        _messageBus = messageBus;

        CollapseCommand = ReactiveCommand.Create(ToggleCollapsed);

        // The glyph points the way the panel moves. Docked left (the default): expand opens it rightward,
        // collapse closes it leftward. A skin can dock it right (editorSide: "right"), which mirrors both, so
        // the arrow direction is flipped — recomputed on a live skin switch. Fat-line arrows, distinct from the
        // workflow tab's fill/fixed toggle.
        var editorOnRight = Observable
            .FromEventPattern(h => skinService.SkinChanged += h, h => skinService.SkinChanged -= h)
            .Select(_ => skinService.EditorOnRight)
            .StartWith(skinService.EditorOnRight);

        _collapseIcon = this.WhenAnyValue(x => x.IsCollapsed)
            .CombineLatest(editorOnRight, CollapseGlyph)
            .ToProperty(this, x => x.CollapseIcon);

        _selectedEditorMinWidth = this.WhenAnyValue(x => x.SelectedEditor)
            .Select(e => e?.MinWidth ?? 0)
            .ToProperty(this, x => x.SelectedEditorMinWidth);

        _selectedEditorResizable = this.WhenAnyValue(x => x.SelectedEditor)
            .Select(e => e?.Resizable ?? false)
            .ToProperty(this, x => x.SelectedEditorResizable);

        var expandedRaw = configuration["Shell:EditorPanelExpanded"];
        IsCollapsed = expandedRaw is not null && bool.TryParse(expandedRaw, out var expanded) && !expanded;

        var editorTabOrder = configuration["Shell:EditorTabOrder"];
        // Only editors with something to show reach the strip. An editor built purely from contributed
        // sections reports no content once nothing contributes to it, so pulling a plugin takes its settings
        // icon with it instead of leaving one in front of an empty panel. The check is generic — the host
        // names no editor and no plugin.
        AvailableEditors = SetupEditors(editors.Where(e => e.HasContent).ToList(), editorTabOrder);

        // The strip is split into two groups: editors that are the face of a content tab stay up top in their
        // current order; the standalone settings/config editors are pinned to the bottom (above the collapse
        // button). Both reference the same instances, so selection and commands are unaffected — this only
        // partitions how they're laid out.
        TabEditors = AvailableEditors.Where(e => e.IsTabEditor).ToArray();

        // The bottom (settings) editors are laid out in spaced clusters. The tab-order string carries a '|'
        // divider marker between clusters, and the divider lines are drawn from those markers — so the whole
        // bottom layout (order *and* grouping) lives in one place (appsettings), not split across code.
        SettingsEditorGroups = BuildSettingsClusters(
            AvailableEditors.Where(e => !e.IsTabEditor),
            ParseClusterStarts(editorTabOrder));

        var lastEditorName = configuration["Shell:LastSelectedEditorTab"];
        var restoredEditor = !string.IsNullOrEmpty(lastEditorName)
            ? AvailableEditors.FirstOrDefault(e => e.EditorName == lastEditorName)
            : null;

        // Restore via SelectEditor (not ChangeSelectedEditor) so reopening the app doesn't re-publish a
        // selection change — the persisted value is already what we're restoring to.
        SelectEditor(restoredEditor ?? AvailableEditors.FirstOrDefault());

        // Plugins (e.g. an empty library tab) can ask the host to surface a specific editor so
        // the user can act on it — bus handlers run off the UI thread, so marshal the selection.
        _messageBus.Subscribe<OpenEditorRequestedEvent>(e => OnUi(() => OpenEditorByName(e.EditorName)));

        // Answer a state request by re-broadcasting the current expand state, so a late-constructed
        // subscriber can learn the collapse state the host restored silently from config at startup.
        _messageBus.Subscribe<EditorPanelStateRequestedEvent>(_ => _messageBus.Publish(new EditorPanelExpandedChangedEvent(!IsCollapsed)));
    }

    public EditorViewModel? SelectedEditor
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public double SelectedEditorMinWidth => _selectedEditorMinWidth.Value;

    public bool SelectedEditorResizable => _selectedEditorResizable.Value;

    public bool IsCollapsed
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public IconDescriptor CollapseIcon => _collapseIcon.Value;

    public ObservableCollection<EditorViewModel> AvailableEditors { get; init; }

    // Top group: editors paired with a content tab. Bottom: standalone settings editors, pinned low and split
    // into spaced clusters at the '|' divider markers in the tab-order string.
    public IReadOnlyList<EditorViewModel> TabEditors { get; }
    public IReadOnlyList<EditorGroupViewModel> SettingsEditorGroups { get; }

    public ICommand CollapseCommand { get; }

    // Points the way the panel moves: rightward when a collapsed left-docked panel would expand (or an expanded
    // right-docked panel would collapse), leftward otherwise. Docking right mirrors the left-docked direction.
    private static IconDescriptor CollapseGlyph(bool collapsed, bool editorOnRight)
        => collapsed ^ editorOnRight
            ? PackIconPhosphorIconsKind.ArrowFatLinesRight
            : PackIconPhosphorIconsKind.ArrowFatLinesLeft;

    private void ToggleCollapsed()
    {
        IsCollapsed = !IsCollapsed;
        _messageBus.Publish(new EditorPanelExpandedChangedEvent(!IsCollapsed));
    }

    private void ChangeSelectedEditor(EditorViewModel editor)
    {
        SelectEditor(editor);
        if (IsCollapsed)
        {
            IsCollapsed = false;
        }

        _messageBus.Publish(new SelectedEditorChangedEvent(editor.EditorName));
    }

    private void OpenEditorByName(string editorName)
    {
        var editor = AvailableEditors.FirstOrDefault(e => e.EditorName == editorName);
        if (editor is not null)
        {
            ChangeSelectedEditor(editor);
        }
    }

    private ObservableCollection<EditorViewModel> SetupEditors(List<EditorViewModel> editors, string? editorTabOrder)
    {
        var sortedEditors = new ObservableCollection<EditorViewModel>();

        if (editorTabOrder is not null)
        {
            // A '|' entry is a divider marker, not an editor name (handled by ParseClusterStarts), so it simply
            // matches no editor here and is skipped along with any unknown name.
            foreach (var editorName in editorTabOrder.Split(',', TabOrderSplitOptions))
            {
                var editorToAdd = editors.FirstOrDefault(mp => mp.EditorName == editorName);
                if (editorToAdd is null)
                {
                    continue;
                }

                sortedEditors.Add(editorToAdd);
                editors.Remove(editorToAdd);
            }
        }

        foreach (var editor in editors)
        {
            sortedEditors.Add(editor);
        }

        foreach (var editor in sortedEditors)
        {
            var captured = editor;
            editor.SelectCommand = ReactiveCommand.Create(() => ChangeSelectedEditor(captured));
        }

        return sortedEditors;
    }

    // The names that begin a new bottom cluster: the editor immediately following each '|' divider marker in
    // the tab-order string. A trailing/duplicated marker with no editor after it just adds nothing.
    private static HashSet<string> ParseClusterStarts(string? editorTabOrder)
    {
        var starts = new HashSet<string>(StringComparer.Ordinal);
        if (editorTabOrder is null)
        {
            return starts;
        }

        var afterDivider = false;
        foreach (var token in editorTabOrder.Split(',', TabOrderSplitOptions))
        {
            if (token == ClusterDivider)
            {
                afterDivider = true;
            }
            else if (afterDivider)
            {
                starts.Add(token);
                afterDivider = false;
            }
        }

        return starts;
    }

    // Walk the ordered settings editors, opening a fresh cluster at the very first one and at every editor the
    // tab-order string marked as a cluster start. Editors not named in the string (appended in registration
    // order) join the current cluster. A divider is drawn above every cluster but the first.
    private static IReadOnlyList<EditorGroupViewModel> BuildSettingsClusters(
        IEnumerable<EditorViewModel> settingsEditors, HashSet<string> clusterStarts)
    {
        var clusters = new List<List<EditorViewModel>>();
        foreach (var editor in settingsEditors)
        {
            if (clusters.Count == 0 || clusterStarts.Contains(editor.EditorName))
            {
                clusters.Add([]);
            }

            clusters[^1].Add(editor);
        }

        return clusters
            .Select((cluster, index) => new EditorGroupViewModel(cluster, index > 0))
            .ToArray();
    }

    private void SelectEditor(EditorViewModel? selectedEditor)
    {
        SelectedEditor = selectedEditor;
        if (selectedEditor is not null)
        {
            selectedEditor.IsSelected = true;
        }

        foreach (var editor in AvailableEditors)
        {
            if (!editor.Equals(selectedEditor))
            {
                editor.IsSelected = false;
            }
        }
    }
}