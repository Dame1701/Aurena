// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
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

        AvailableEditors = SetupEditors(editors.ToList(), configuration["Shell:EditorTabOrder"]);

        // The strip is split into two groups: editors that are the face of a content tab stay up top in their
        // current order; the standalone settings/config editors are pinned to the bottom (above the collapse
        // button). Both reference the same instances, so selection and commands are unaffected — this only
        // partitions how they're laid out.
        TabEditors = AvailableEditors.Where(e => e.IsTabEditor).ToArray();

        // The bottom (settings) editors are further split into clusters by their declared EditorGroup, rendered
        // with a small gap between them as a visual aid. Cluster order is the enum's declared order; within a
        // cluster, editors keep their configured tab order (GroupBy preserves encounter order). The host groups
        // generically by the declared enum — it never names an individual editor.
        SettingsEditorGroups = AvailableEditors
            .Where(e => !e.IsTabEditor)
            .GroupBy(e => e.EditorGroup)
            .OrderBy(g => g.Key)
            // A divider line marks each boundary, so every cluster but the first shows a separator above it.
            .Select((g, index) => new EditorGroupViewModel(g.ToArray(), showSeparator: index > 0))
            .ToArray();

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
    // into spaced clusters by EditorGroup.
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
            foreach (var editorName in editorTabOrder.Split(','))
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