// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Collections.ObjectModel;
using System.Reactive.Disposables.Fluent;
using System.Reactive.Linq;
using System.Windows.Input;
using Aurena.Core;
using Aurena.Core.Models;
using Aurena.UI.Icons;
using Material.Icons;
using ReactiveUI;
using Serilog;

namespace Aurena.UI.Editors;

public class MediaPoolsEditorViewModel : EditorViewModel
{
    private readonly IMediaPoolService _mediaPoolService;
    private CancellationTokenSource? _validationCts;

    public MediaPoolsEditorViewModel(IMediaPoolService mediaPoolService)
    {
        _mediaPoolService = mediaPoolService;

        Pools = [];

        AddCommand = ReactiveCommand.CreateFromTask(AddPoolAsync);
        SaveCommand = ReactiveCommand.CreateFromTask(SavePoolAsync);
        DeleteCommand = ReactiveCommand.CreateFromTask(DeletePoolAsync);

        BrowseCommand = ReactiveCommand.CreateFromTask(() => BrowseRequestedAsync?.Invoke() ?? Task.CompletedTask);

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

    public override IconDescriptor Icon => MaterialIconKind.Harddisk;
    public override string FriendlyName => "Media Pools";
    public override string EditorName => "MediaPools";
    public override double MinWidth => 610;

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
        Pools.Clear();
        foreach (var pool in pools)
        {
            Pools.Add(ToItem(pool));
        }

        await EnforceDefaultAsync();
        SelectedPool = Pools.FirstOrDefault();
        StartPathValidation();
    }

    private async Task AddPoolAsync()
    {
        var added = ToItem(await _mediaPoolService.AddAsync("New Pool", string.Empty, Pools.Count == 0));
        Pools.Add(added);
        SortPools();
        SelectedPool = added;
    }

    private async Task SavePoolAsync()
    {
        if (SelectedPool is null)
        {
            return;
        }

        if (string.IsNullOrWhiteSpace(EditName))
        {
            if (ValidationFailedAsync != null)
            {
                await ValidationFailedAsync("Please enter a name for the media pool.");
            }

            return;
        }

        if (string.IsNullOrWhiteSpace(EditRootPath) || !Directory.Exists(EditRootPath))
        {
            if (ValidationFailedAsync != null)
            {
                await ValidationFailedAsync(
                    $"The path '{EditRootPath}' does not exist or is not accessible.\n\nPlease enter a valid directory path.");
            }

            return;
        }

        SelectedPool.Name = EditName;
        SelectedPool.RootPath = EditRootPath;
        SelectedPool.IsDefault = EditIsDefault;

        var savedId = SelectedPool.Id;

        await _mediaPoolService.UpdateAsync(ToModel(SelectedPool));

        var pools = await _mediaPoolService.GetAllAsync();
        Pools.Clear();
        foreach (var pool in pools)
        {
            Pools.Add(ToItem(pool));
        }

        SelectedPool = Pools.FirstOrDefault(p => p.Id == savedId);
        StartPathValidation();
    }

    private async Task DeletePoolAsync()
    {
        if (SelectedPool is null)
        {
            return;
        }

        if (Pools.Count <= 1)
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