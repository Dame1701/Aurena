// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using System.Collections.ObjectModel;
using System.Reactive.Concurrency;
using System.Reactive.Disposables.Fluent;
using System.Reactive.Linq;
using System.Windows.Input;
using Aurena.Core;
using Aurena.Core.Models;
using Aurena.Core.TypedIds;
using Aurena.UI.Extensions;
using Aurena.UI.Icons;
using IconPacks.Avalonia.PhosphorIcons;
using ReactiveUI;
using ReactiveUI.Avalonia;
using Serilog;

namespace Aurena.UI.Editors;

public class MediaPoolsEditorViewModel : EditorViewModel
{

    private const string DefaultPoolName = "New Pool";

    // Path comparison follows the host filesystem: Windows is case-insensitive, POSIX is not.
    private static readonly StringComparison PathComparison =
        OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
    private readonly IMediaPoolService _mediaPoolService;
    private readonly ObservableAsPropertyHelper<string> _pathWarningMessage;
    private readonly ObservableAsPropertyHelper<bool> _showPathWarning;
    private CancellationTokenSource? _validationCts;

    public MediaPoolsEditorViewModel(IMediaPoolService mediaPoolService)
    {
        _mediaPoolService = mediaPoolService;

        Pools = [];

        // Save is only possible once the pool has a name and a path that actually resolves to an
        // existing directory — and doesn't overlap another pool (nesting causes scan duplicates).
        var canSave = this.WhenAnyValue(
            x => x.EditName,
            x => x.IsEditPathValid,
            x => x.OverlappingPoolName,
            (name, pathValid, overlap) => !string.IsNullOrWhiteSpace(name) && pathValid && overlap is null);

        AddCommand = ReactiveCommand.CreateFromTask(AddPoolAsync);
        SaveCommand = ReactiveCommand.CreateFromTask(SavePoolAsync, canSave);
        DeleteCommand = ReactiveCommand.CreateFromTask(DeletePoolAsync);

        BrowseCommand = ReactiveCommand.CreateFromTask(() => BrowseRequestedAsync?.Invoke() ?? Task.CompletedTask);

        // Live-validate the edited path off the UI thread (Directory.Exists can block on network
        // shares) and surface a warning only once the user has actually typed/picked a path.
        this.WhenAnyValue(x => x.EditRootPath)
            .Throttle(TimeSpan.FromMilliseconds(300), Scheduler.Default)
            .Select(path => !string.IsNullOrWhiteSpace(path) && Directory.Exists(path.Trim()))
            .ObserveOn(AvaloniaScheduler.Instance)
            .Subscribe(valid => IsEditPathValid = valid);

        // Overlap is a pure path-string check against the other pools (no filesystem hit), so it can
        // resolve synchronously as the path changes; carries the offending pool's name for the hint.
        this.WhenAnyValue(x => x.EditRootPath)
            .Select(FindOverlappingPoolName)
            .Subscribe(name => OverlappingPoolName = name);

        _showPathWarning = this.WhenAnyValue(
                x => x.IsEditing,
                x => x.EditRootPath,
                x => x.IsEditPathValid,
                x => x.OverlappingPoolName,
                (editing, path, valid, overlap) =>
                    editing && !string.IsNullOrWhiteSpace(path) && (!valid || overlap is not null))
            .ToProperty(this, x => x.ShowPathWarning);

        _pathWarningMessage = this.WhenAnyValue(
                x => x.IsEditPathValid,
                x => x.OverlappingPoolName,
                (valid, overlap) => !valid
                    ? "This folder doesn't exist or isn't accessible."
                    : overlap is not null
                        ? $"This folder overlaps the ‘{overlap}’ pool — pools can’t be nested inside one another."
                        : string.Empty)
            .ToProperty(this, x => x.PathWarningMessage);

        this.WhenActivated(disposables =>
        {
            this.WhenAnyValue(x => x.IsSelected)
                .Subscribe(selected =>
                {
                    if (selected)
                    {
                        StartPathValidation();
                    }
                    else
                    {
                        CancelPathValidation();
                    }
                })
                .DisposeWith(disposables);
        });
    }

    public override IconDescriptor Icon => PackIconPhosphorIconsKind.HardDrive;
    public override string FriendlyName => "Media Pools";
    public override string EditorName => "MediaPools";
    public override EditorGroup EditorGroup => EditorGroup.Collection;

    public override bool Resizable => true;

    public ObservableCollection<MediaPoolItem> Pools { get; }

    public MediaPoolItem? SelectedPool
    {
        get;
        set
        {
            this.RaiseAndSetIfChanged(ref field, value);
            if (value is not null)
            {
                EditName = value.Name;
                EditRootPath = value.RootPath;
                EditIsDefault = value.IsDefault;
                IsEditing = true;
            }
            else
            {
                IsEditing = false;
            }
        }
    }

    public string EditName
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    } = string.Empty;

    public string EditRootPath
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    } = string.Empty;

    public bool EditIsDefault
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public bool IsEditing
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    // Whether the currently edited path resolves to an existing, accessible directory.
    public bool IsEditPathValid
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    // Name of an existing pool the edited path overlaps (contains, is contained by, or equals), or
    // null when the path is free of conflicts. Drives both the save gate and the warning text.
    public string? OverlappingPoolName
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    // Drives the inline path hint: shown when a path has been entered and is invalid or overlapping.
    public bool ShowPathWarning => _showPathWarning.Value;

    // The text for that inline hint — reason depends on which check failed.
    public string PathWarningMessage => _pathWarningMessage.Value;

    public ICommand AddCommand { get; }
    public ICommand SaveCommand { get; }
    public ICommand DeleteCommand { get; }
    public ICommand BrowseCommand { get; }
    public Func<Task<bool>>? ConfirmDeleteRequested { get; set; }

    public override async Task InitialiseAsync()
    {
        await LoadPoolsAsync();
    }

    public event Func<Task>? BrowseRequestedAsync;
    public event Func<string, Task>? ValidationFailedAsync;

    private static MediaPoolItem ToItem(MediaPool pool)
        => new()
        {
            Id = pool.Id,
            Name = pool.Name,
            RootPath = pool.RootPath,
            IsDefault = pool.IsDefault
        };

    private static MediaPool ToModel(MediaPoolItem item)
        => new()
        {
            Id = item.Id,
            Name = item.Name,
            RootPath = item.RootPath,
            IsDefault = item.IsDefault
        };

    private async Task LoadPoolsAsync()
    {
        var pools = await _mediaPoolService.GetAllAsync();
        Pools.ReplaceWith(pools.Select(ToItem));

        await EnforceDefaultAsync();
        SelectedPool = Pools.FirstOrDefault();
        StartPathValidation();
    }

    private async Task AddPoolAsync()
    {
        // A new pool starts life as an in-memory draft — nothing is persisted until Save validates
        // the path, so the library can never end up gated on a pool that points nowhere. Reuse an
        // existing draft rather than stacking up several if Add is clicked repeatedly.
        var draft = Pools.FirstOrDefault(p => p.IsNew);
        if (draft is null)
        {
            draft = new MediaPoolItem
            {
                Id = MediaPoolId.Generate(),
                Name = DefaultPoolName,
                RootPath = string.Empty,
                IsDefault = Pools.Count == 0,
                IsPathValid = false,
                IsNew = true
            };
            Pools.Add(draft);
            SortPools();
        }

        SelectedPool = draft;

        // A pool with no path is useless, so open the folder picker straight away to nudge the
        // user into choosing one (it fills EditRootPath; they still review and Save as usual).
        if (BrowseRequestedAsync is not null)
        {
            await BrowseRequestedAsync.Invoke();
        }
    }

    private async Task SavePoolAsync()
    {
        // Backstop only: SaveCommand's canExecute already requires a name, a resolving path and no
        // overlap, so this guards against any of those changing between validation and the click.
        if (SelectedPool is null
            || string.IsNullOrWhiteSpace(EditName)
            || !Directory.Exists(EditRootPath.Trim())
            || FindOverlappingPoolName(EditRootPath) is not null)
        {
            return;
        }

        var name = EditName.Trim();
        var path = EditRootPath.Trim();

        // A draft is inserted here for the first time; an existing pool is updated in place. Either
        // way the service publishes MediaPoolsChangedEvent, so the library tabs re-gate live.
        var savedId = SelectedPool.IsNew
            ? (await _mediaPoolService.AddAsync(name, path, EditIsDefault)).Id
            : await UpdateSelectedPoolAsync(name, path);

        var pools = await _mediaPoolService.GetAllAsync();
        Pools.ReplaceWith(pools.Select(ToItem));

        SelectedPool = Pools.FirstOrDefault(p => p.Id == savedId);
        StartPathValidation();
    }

    private async Task<MediaPoolId> UpdateSelectedPoolAsync(string name, string path)
    {
        SelectedPool!.Name = name;
        SelectedPool.RootPath = path;
        SelectedPool.IsDefault = EditIsDefault;

        await _mediaPoolService.UpdateAsync(ToModel(SelectedPool));
        return SelectedPool.Id;
    }

    private async Task DeletePoolAsync()
    {
        if (SelectedPool is null)
        {
            return;
        }

        // Deleting an unsaved draft is just cancelling the add — drop it locally, nothing to remove
        // from the store, and the "keep at least one pool" rule doesn't apply.
        if (SelectedPool.IsNew)
        {
            Pools.Remove(SelectedPool);
            SelectedPool = Pools.FirstOrDefault();
            return;
        }

        if (Pools.Count(p => !p.IsNew) <= 1)
        {
            if (ValidationFailedAsync != null)
            {
                await ValidationFailedAsync("You must have at least one media pool.");
            }

            return;
        }

        if (ConfirmDeleteRequested is not null && !await ConfirmDeleteRequested())
        {
            return;
        }

        await _mediaPoolService.DeleteAsync(SelectedPool.Id);
        Pools.Remove(SelectedPool);
        await EnforceDefaultAsync();
        SelectedPool = Pools.FirstOrDefault();
    }

    public void ApplyBrowsedPath(string path)
    {
        EditRootPath = path;

        // Auto-name a fresh pool after the folder the user just picked (e.g. /music/retro/Amstrad
        // → "Amstrad"), but never clobber a name they've deliberately typed over the default.
        if (string.IsNullOrWhiteSpace(EditName) || EditName == DefaultPoolName)
        {
            var folderName = DeriveNameFromPath(path);
            if (!string.IsNullOrEmpty(folderName))
            {
                EditName = folderName;
            }
        }
    }

    // The last path segment, tolerant of trailing separators (Path.GetFileName returns "" for a
    // path ending in a slash).
    private static string DeriveNameFromPath(string path)
        => Path.GetFileName(path.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));

    // The name of the first other pool the given path overlaps, or null if it stands clear. Overlap
    // is symmetric: an equal path, a path nested in a pool, or a path a pool is nested in all count,
    // because any of them would make a scan visit the same files under two pools.
    private string? FindOverlappingPoolName(string? path)
    {
        var candidate = NormalisePath(path);
        if (candidate.Length == 0)
        {
            return null;
        }

        var selfId = SelectedPool?.Id;
        foreach (var pool in Pools)
        {
            if (selfId is { } id && pool.Id == id)
            {
                continue;
            }

            var existing = NormalisePath(pool.RootPath);
            if (existing.Length == 0)
            {
                continue;
            }

            if (string.Equals(candidate, existing, PathComparison)
                || IsWithin(candidate, existing)
                || IsWithin(existing, candidate))
            {
                return pool.Name;
            }
        }

        return null;
    }

    private static bool IsWithin(string child, string parent)
        => child.StartsWith(parent + Path.DirectorySeparatorChar, PathComparison);

    // Canonicalise for comparison: resolve to a full path and drop any trailing separator. Returns
    // empty for blank or malformed input so callers treat it as "nothing to compare".
    private static string NormalisePath(string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return string.Empty;
        }

        try
        {
            return Path.TrimEndingDirectorySeparator(Path.GetFullPath(path.Trim()));
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return string.Empty;
        }
    }

    // Reorders the live collection in place to the shared display order without rebuilding it,
    // so the selected item's identity is preserved.
    private void SortPools()
    {
        var ordered = Pools.InDisplayOrder().ToList();
        for (var target = 0; target < ordered.Count; target++)
        {
            var current = Pools.IndexOf(ordered[target]);
            if (current != target)
            {
                Pools.Move(current, target);
            }
        }
    }

    private async Task EnforceDefaultAsync()
    {
        if (Pools.Count == 1 && !Pools[0].IsDefault)
        {
            Pools[0].IsDefault = true;
            await _mediaPoolService.SetDefaultAsync(Pools[0].Id);
        }
    }

    private void StartPathValidation()
    {
        _validationCts?.Cancel();
        _validationCts = new CancellationTokenSource();
        Observable.StartAsync(() => ValidatePathsAsync(_validationCts.Token))
            .Subscribe(_ => { }, ex => Log.Logger.Error(ex, "Media pool path validation failed"));
    }

    private void CancelPathValidation()
    {
        _validationCts?.Cancel();
        _validationCts = null;
    }

    private async Task ValidatePathsAsync(CancellationToken ct)
    {
        foreach (var pool in Pools.ToList())
        {
            if (ct.IsCancellationRequested)
            {
                return;
            }

            pool.IsPathValid = await Task.Run(() => Directory.Exists(pool.RootPath), ct);
        }
    }
}