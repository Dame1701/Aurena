// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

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
using ReactiveUI;
using ReactiveUI.Avalonia;
using Serilog;
using IconPacks.Avalonia.PhosphorIcons;

namespace Aurena.UI.Editors;

public class MediaPoolsEditorViewModel : EditorViewModel
{
    private readonly IMediaPoolService _mediaPoolService;
    private readonly ObservableAsPropertyHelper<bool> _showPathWarning;
    private CancellationTokenSource? _validationCts;

    public MediaPoolsEditorViewModel(IMediaPoolService mediaPoolService)
    {
        _mediaPoolService = mediaPoolService;

        Pools = [];

        // Save is only possible once the pool has a name and a path that actually resolves to an
        // existing directory — the user can't persist (or "Add" into existence) a broken pool.
        var canSave = this.WhenAnyValue(
            x => x.EditName,
            x => x.IsEditPathValid,
            (name, pathValid) => !string.IsNullOrWhiteSpace(name) && pathValid);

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

        _showPathWarning = this.WhenAnyValue(
                x => x.IsEditing,
                x => x.EditRootPath,
                x => x.IsEditPathValid,
                (editing, path, valid) => editing && !string.IsNullOrWhiteSpace(path) && !valid)
            .ToProperty(this, x => x.ShowPathWarning);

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

    // Drives the inline "folder not found" hint: only when a path has been entered and is invalid.
    public bool ShowPathWarning => _showPathWarning.Value;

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
    {
        return new MediaPoolItem
        {
            Id = pool.Id,
            Name = pool.Name,
            RootPath = pool.RootPath,
            IsDefault = pool.IsDefault
        };
    }

    private static MediaPool ToModel(MediaPoolItem item)
    {
        return new MediaPool
        {
            Id = item.Id,
            Name = item.Name,
            RootPath = item.RootPath,
            IsDefault = item.IsDefault
        };
    }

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
                Name = "New Pool",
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
        // Backstop only: SaveCommand's canExecute already requires a name and a resolving path, so
        // this guards against the path vanishing between validation and the click.
        if (SelectedPool is null || string.IsNullOrWhiteSpace(EditName) || !Directory.Exists(EditRootPath.Trim()))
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