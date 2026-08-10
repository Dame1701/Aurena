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
        IEnumerable<EditorViewModel> editors)
        : base(dispatcher)
    {
        _messageBus = messageBus;

        CollapseCommand = ReactiveCommand.Create(ToggleCollapsed);

        // The panel is docked on the left, so the glyph points the way it moves: expand opens it rightward,
        // collapse closes it leftward. Fat-line arrows, distinct from the workflow tab's fill/fixed toggle.
        _collapseIcon = this.WhenAnyValue(x => x.IsCollapsed)
            .Select<bool, IconDescriptor>(c =>
                c ? PackIconPhosphorIconsKind.ArrowFatLinesRight : PackIconPhosphorIconsKind.ArrowFatLinesLeft)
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

        var lastEditorName = configuration["Shell:LastSelectedEditorTab"];
        var restoredEditor = !string.IsNullOrEmpty(lastEditorName)
            ? AvailableEditors.FirstOrDefault(e => e.EditorName == lastEditorName)
            : null;

        // Restore via SelectEditor (not ChangeSelectedEditor) so reopening the app doesn't re-publish a
        // selection change — the persisted value is already what we're restoring to.
        SelectEditor(restoredEditor ?? AvailableEditors.FirstOrDefault());

        // Plugins (e.g. an empty library tab) can ask the host to surface a specific editor so
        // the user can act on it — bus handlers run off the UI thread, so marshal the selection.
        _messageBus.Subscribe<OpenEditorRequestedEvent>(e =>
            OnUi(() => OpenEditorByName(e.EditorName)));

        // Answer a state request by re-broadcasting the current expand state, so a late-constructed
        // subscriber can learn the collapse state the host restored silently from config at startup.
        _messageBus.Subscribe<EditorPanelStateRequestedEvent>(_ =>
            _messageBus.Publish(new EditorPanelExpandedChangedEvent(!IsCollapsed)));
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

    public ICommand CollapseCommand { get; }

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