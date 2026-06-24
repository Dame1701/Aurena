// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Collections.ObjectModel;
using System.Reactive;
using System.Windows.Input;
using Aurena.Core.SmartPlaylists;
using Aurena.UI.Extensions;
using Aurena.UI.Threading;
using Avalonia.Threading;
using Microsoft.Extensions.Logging;
using ReactiveUI;

namespace Playlists.Plugin.SmartPlaylists;

// The dialog's view model: builds a SmartPlaylistDefinition from the Rules / Sorting / Limit sections,
// tests it against the engine for a live match count and preview, and yields the finished definition on
// save. It owns no persistence — the editor view model turns a saved result into a playlist.
internal sealed class SmartPlaylistEditorViewModel : ReactiveObject
{
    private const int PreviewCount = 50;

    private readonly ITrackPropertyCatalog _catalog;
    private readonly IDispatcher _dispatcher;
    private readonly ISmartPlaylistEngine _engine;
    private readonly ILogger<SmartPlaylistEditorViewModel> _logger;
    private readonly SmartPlaylistValidator _validator;

    private IReadOnlyList<string> _genres = [];

    public SmartPlaylistEditorViewModel(
        ITrackPropertyCatalog catalog,
        ISmartPlaylistEngine engine,
        SmartPlaylistValidator validator,
        IDispatcher dispatcher,
        ILogger<SmartPlaylistEditorViewModel> logger)
    {
        _catalog = catalog;
        _engine = engine;
        _validator = validator;
        _dispatcher = dispatcher;
        _logger = logger;

        // Genre has no scalar column to order by, so it isn't offered as a sort property.
        SortableProperties = catalog.Properties.Where(p => p.Editor != ValueEditorKind.Genre).ToList();

        AddRuleCommand = ReactiveCommand.Create(AddRule);
        AddSortCommand = ReactiveCommand.Create(AddSort);
        TestCommand = ReactiveCommand.CreateFromTask(PreviewOrClearAsync);
        SaveCommand = ReactiveCommand.Create(Save);
        CancelCommand = ReactiveCommand.Create(() => CloseRequested?.Invoke());

        // The match-all/any choice only matters with two or more rules; below that there is nothing
        // to combine, so the dropdown hides and the mode falls back to "match all".
        Rules.CollectionChanged += (_, _) =>
        {
            if (Rules.Count <= 1)
            {
                MatchModeIndex = 0;
            }

            // A smart playlist must keep at least one rule, so the sole remaining rule can't be removed.
            foreach (var rule in Rules)
            {
                rule.CanRemove = Rules.Count > 1;
            }

            this.RaisePropertyChanged(nameof(ShowMatchMode));
        };

        SelectedLimit = Limits[1];
    }

    public ObservableCollection<RuleRowViewModel> Rules { get; } = [];

    public ObservableCollection<SortRowViewModel> Sorts { get; } = [];

    public ObservableCollection<SmartPreviewRow> PreviewRows { get; } = [];

    public IReadOnlyList<PropertyDescriptor> SortableProperties { get; }

    public IReadOnlyList<LimitOption> Limits { get; } =
    [
        new("50 tracks", 50),
        new("100 tracks", 100),
        new("500 tracks", 500),
        new("Unlimited", null)
    ];

    public ICommand AddRuleCommand { get; }
    public ICommand AddSortCommand { get; }
    public ReactiveCommand<Unit, Unit> TestCommand { get; }
    public ICommand SaveCommand { get; }
    public ICommand CancelCommand { get; }

    // Raised when the dialog should close (save or cancel). The view subscribes to close the window.
    public Action? CloseRequested { get; set; }

    // The result the editor view model reads once the dialog closes.
    public bool Saved { get; private set; }

    public string Name
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    } = "New Smart Playlist";

    // 0 = match all rules (AND), 1 = match any (OR).
    public int MatchModeIndex
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    // Only shown with more than one rule — a single rule has no combinator to pick.
    public bool ShowMatchMode => Rules.Count > 1;

    public LimitOption SelectedLimit
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value!);
    } = null!;

    public string? MatchCountText
    {
        get;
        private set
        {
            this.RaiseAndSetIfChanged(ref field, value);
            this.RaisePropertyChanged(nameof(PreviewButtonText));
        }
    }

    // Results are showing once a preview has run; the button then offers to clear them.
    private bool HasPreview => !string.IsNullOrEmpty(MatchCountText);

    // The preview/clear toggle's caption, flipped by MatchCountText changing.
    public string PreviewButtonText => HasPreview ? "Clear" : "Preview";

    public string? ValidationError
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public bool IsTesting
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    // Seeds the editor for a new (definition == null) or existing definition. Genres load in the
    // background so the dropdown is populated without blocking the open.
    public async Task InitialiseAsync(string name, SmartPlaylistDefinition? definition)
    {
        Name = name;

        try
        {
            _genres = await _engine.GetGenresAsync();
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to load genres for the smart playlist editor");
        }

        if (definition is null)
        {
            AddRule();
            return;
        }

        foreach (var node in definition.Root.Children.OfType<Rule>())
        {
            var row = NewRuleRow();
            row.LoadFrom(node);
            Rules.Add(row);
        }

        if (Rules.Count == 0)
        {
            AddRule();
        }

        // Applied after the rules are loaded: adding them resets the mode to "match all" while the
        // count is ≤ 1, so set the persisted mode last to preserve it for multi-rule definitions.
        MatchModeIndex = definition.Root.Operator == LogicalOperator.Or ? 1 : 0;

        foreach (var sort in definition.Sorts)
        {
            Sorts.Add(new SortRowViewModel(SortableProperties, RemoveSort, sort));
        }

        SelectedLimit = Limits.FirstOrDefault(l => l.Value == definition.MaxTracks) ?? Limits[^1];
    }

    public string BuildDefinitionJson()
    {
        return SmartPlaylistSerializer.Serialize(BuildDefinition());
    }

    private SmartPlaylistDefinition BuildDefinition()
    {
        var op = MatchModeIndex == 1 ? LogicalOperator.Or : LogicalOperator.And;
        var rules = Rules.Select(r => (QueryNode)r.ToRule()).ToList();
        var sorts = Sorts.Select(s => s.ToSort()).ToList();
        return new SmartPlaylistDefinition(new RuleGroup(op, rules), sorts, SelectedLimit.Value);
    }

    private RuleRowViewModel NewRuleRow()
    {
        return new RuleRowViewModel(_catalog, _genres, RemoveRule);
    }

    private void AddRule()
    {
        Rules.Add(NewRuleRow());
    }

    private void RemoveRule(RuleRowViewModel row)
    {
        Rules.Remove(row);
    }

    private void AddSort()
    {
        Sorts.Add(new SortRowViewModel(SortableProperties, RemoveSort));
    }

    private void RemoveSort(SortRowViewModel row)
    {
        Sorts.Remove(row);
    }

    // The Preview button toggles: run the query when no results are shown, clear them when they are.
    private async Task PreviewOrClearAsync()
    {
        if (HasPreview)
        {
            MatchCountText = null;
            PreviewRows.Clear();
            return;
        }

        await TestAsync();
    }

    private async Task TestAsync()
    {
        var definition = BuildDefinition();
        var validation = _validator.Validate(definition);
        if (!validation.IsValid)
        {
            ValidationError = string.Join(" ", validation.Errors);
            MatchCountText = null;
            PreviewRows.Clear();
            return;
        }

        ValidationError = null;
        IsTesting = true;
        try
        {
            var count = await _engine.CountAsync(definition);
            var preview = await _engine.PreviewAsync(definition, PreviewCount);

            await _dispatcher.InvokeAsync(() =>
            {
                MatchCountText = $"Matches {count} track{(count == 1 ? string.Empty : "s")}";
                PreviewRows.ReplaceWith(preview);
            });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to test smart playlist");
            ValidationError = "Could not evaluate the query — see logs for details.";
        }
        finally
        {
            IsTesting = false;
        }
    }

    private void Save()
    {
        var validation = _validator.Validate(BuildDefinition());
        if (!validation.IsValid)
        {
            ValidationError = string.Join(" ", validation.Errors);
            return;
        }

        Saved = true;
        CloseRequested?.Invoke();
    }
}