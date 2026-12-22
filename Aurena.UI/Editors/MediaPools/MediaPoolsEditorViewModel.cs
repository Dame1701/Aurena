// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Collections.ObjectModel;
using System.Reactive.Concurrency;
using System.Reactive.Disposables.Fluent;
using System.Reactive.Linq;
using System.Windows.Input;
using Aurena.Core;
using Aurena.Core.MediaLibrary;
using Aurena.Core.Models;
using Aurena.Core.Security;
using Aurena.Core.TypedIds;
using Aurena.Extensibility;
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

    // The pool kinds offered in the type selector, in display order. Only LocalFolder is functional today;
    // the network kinds render a "coming soon" placeholder and can't be saved yet.
    private static readonly (PoolKind Kind, string DisplayName)[] KindCatalog =
    [
        (PoolKind.LocalFolder, "Local Folder"),
        (PoolKind.Smb, "SMB"),
        (PoolKind.Nfs, "NFS")
    ];

    // Path comparison follows the host filesystem: Windows is case-insensitive, POSIX is not.
    private static readonly StringComparison PathComparison =
        OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

    // One reused body per kind, kept for the whole editor lifetime so switching type and back doesn't lose
    // typed input, and so the path validation can subscribe to the local one once (no per-swap re-wiring).
    private readonly LocalPoolSettingsViewModel _localSettings;

    private readonly IMediaPoolService _mediaPoolService;
    private readonly NfsPoolSettingsViewModel _nfsSettings;
    private readonly ObservableAsPropertyHelper<string> _pathWarningMessage;
    private readonly IReadOnlyList<IPoolContentContributor> _poolContentContributors;
    private readonly ISecretStore _secretStore;
    private readonly ObservableAsPropertyHelper<bool> _showPathWarning;
    private readonly SmbPoolSettingsViewModel _smbSettings;
    private CancellationTokenSource? _validationCts;

    public MediaPoolsEditorViewModel(
        IMediaPoolService mediaPoolService, IShareMounter shareMounter, ISecretStore secretStore,
        IEnumerable<IPoolContentContributor> poolContentContributors)
    {
        _mediaPoolService = mediaPoolService;
        _secretStore = secretStore;
        _poolContentContributors = poolContentContributors.ToList();

        Pools = [];

        BrowseCommand = ReactiveCommand.CreateFromTask(() => BrowseRequestedAsync?.Invoke() ?? Task.CompletedTask);

        _localSettings = new LocalPoolSettingsViewModel(BrowseCommand);
        _smbSettings = new SmbPoolSettingsViewModel(shareMounter, secretStore);
        _nfsSettings = new NfsPoolSettingsViewModel(shareMounter, secretStore);
        CurrentSettings = _localSettings;

        KindItems = KindCatalog
            .Select((k, i) => new PoolKindSelectorItemViewModel(
                k.Kind, k.DisplayName, kind => SelectedKind = kind, i == 0, i == KindCatalog.Length - 1))
            .ToList();
        SyncKindItems(SelectedKind);

        // Whether the current network body has its required fields — flattened from whichever body is live, so
        // the gate tracks the SMB/NFS form the user is filling. False while a local pool is selected.
        var networkComplete = this.WhenAnyValue(x => x.CurrentSettings)
            .Select(body => body is NetworkPoolSettingsViewModel net
                ? net.WhenAnyValue(n => n.IsComplete)
                : Observable.Return(false))
            .Switch();

        // Save gate depends on kind: a local pool needs a name + a path that resolves to an existing directory
        // and doesn't overlap another pool (nesting causes scan duplicates); a network pool needs a name + a
        // complete connection descriptor.
        var canSave = this.WhenAnyValue(x => x.EditName).CombineLatest(this.WhenAnyValue(x => x.SelectedKind),
            this.WhenAnyValue(x => x.IsEditPathValid),
            this.WhenAnyValue(x => x.OverlappingPoolName),
            networkComplete,
            (name, kind, pathValid, overlap, netComplete) => !string.IsNullOrWhiteSpace(name)
                                                             && (kind == PoolKind.LocalFolder ? pathValid && overlap is null : netComplete));

        AddCommand = ReactiveCommand.CreateFromTask(AddPoolAsync);
        SaveCommand = ReactiveCommand.CreateFromTask(SavePoolAsync, canSave);
        DeleteCommand = ReactiveCommand.CreateFromTask(DeletePoolAsync);

        var rootPathChanged = _localSettings.WhenAnyValue(x => x.RootPath);

        // Live-validate the edited path off the UI thread (Directory.Exists can block on network shares) and
        // surface a warning only once the user has actually typed/picked a path.
        rootPathChanged
            .Throttle(TimeSpan.FromMilliseconds(300), Scheduler.Default)
            .Select(path => !string.IsNullOrWhiteSpace(path) && Directory.Exists(path.Trim()))
            .ObserveOn(AvaloniaScheduler.Instance)
            .Subscribe(valid => IsEditPathValid = valid);

        // Overlap is a pure path-string check against the other pools (no filesystem hit), so it can resolve
        // synchronously as the path changes; carries the offending pool's name for the hint.
        rootPathChanged
            .Select(FindOverlappingPoolName)
            .Subscribe(name => OverlappingPoolName = name);

        _showPathWarning = this.WhenAnyValue(
                x => x.IsEditing,
                x => x.SelectedKind,
                x => x.IsEditPathValid,
                x => x.OverlappingPoolName,
                (editing, kind, valid, overlap) => (editing, kind, valid, overlap))
            .CombineLatest(rootPathChanged, (state, path) =>
                state.editing && state.kind == PoolKind.LocalFolder && !string.IsNullOrWhiteSpace(path)
                && (!state.valid || state.overlap is not null))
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

    public override bool Resizable => true;

    public ObservableCollection<MediaPoolItem> Pools { get; }

    // The type-selector strip and the body it swaps in.
    public IReadOnlyList<PoolKindSelectorItemViewModel> KindItems { get; }

    public PoolTypeSettingsViewModel CurrentSettings
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public MediaPoolItem? SelectedPool
    {
        get;
        set
        {
            this.RaiseAndSetIfChanged(ref field, value);
            if (value is not null)
            {
                EditName = value.Name;
                EditIsDefault = value.IsDefault;
                // Push the pool's details into the bodies, then swap to its kind (which also sets PoolId).
                _localSettings.RootPath = value.Kind == PoolKind.LocalFolder ? value.RootPath : string.Empty;
                LoadNetworkSettings(value);
                SelectedKind = value.Kind;
                IsEditing = true;
            }
            else
            {
                IsEditing = false;
            }
        }
    }

    // Drives the type selector. Setting it swaps the body VM and re-syncs the toggle strip. When a network body
    // becomes current it's told which pool it edits, so its Test-connection can build the descriptor + key.
    public PoolKind SelectedKind
    {
        get;
        set
        {
            this.RaiseAndSetIfChanged(ref field, value);
            CurrentSettings = value switch
            {
                PoolKind.Smb => _smbSettings,
                PoolKind.Nfs => _nfsSettings,
                _ => _localSettings
            };
            if (CurrentSettings is NetworkPoolSettingsViewModel network)
            {
                network.PoolId = SelectedPool?.Id ?? MediaPoolId.Empty;
            }

            SyncKindItems(value);
        }
    } = PoolKind.LocalFolder;

    public string EditName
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

    // Name of an existing pool the edited path overlaps (contains, is contained by, or equals), or null when
    // the path is free of conflicts. Drives both the save gate and the warning text.
    public string? OverlappingPoolName
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    // Drives the inline path hint: shown when a local path has been entered and is invalid or overlapping.
    public bool ShowPathWarning => _showPathWarning.Value;

    // The text for that inline hint — reason depends on which check failed.
    public string PathWarningMessage => _pathWarningMessage.Value;

    public ICommand AddCommand { get; }
    public ICommand SaveCommand { get; }
    public ICommand DeleteCommand { get; }
    public ICommand BrowseCommand { get; }
    // The view supplies the confirm dialog; the VM passes the message (it names the track count a hard cascade
    // will remove, which only the VM can total across the pool-content contributors).
    public Func<string, Task<bool>>? ConfirmDeleteRequested { get; set; }

    // The local body as seen when the selected kind is LocalFolder; null while a network kind is selected.
    private LocalPoolSettingsViewModel? CurrentLocal => CurrentSettings as LocalPoolSettingsViewModel;

    // The network body for the current kind, or null when a local pool is selected.
    private NetworkPoolSettingsViewModel? CurrentNetwork => CurrentSettings as NetworkPoolSettingsViewModel;

    public override async Task InitialiseAsync()
    {
        await LoadPoolsAsync();
    }

    public event Func<Task>? BrowseRequestedAsync;
    public event Func<string, Task>? ValidationFailedAsync;

    // Populate the network bodies from a pool's descriptor so selecting an existing network pool shows its
    // details. The password is never loaded back (it lives in the secret store); a blank password on Save
    // means "keep the stored one".
    private void LoadNetworkSettings(MediaPoolItem pool)
    {
        var target = pool.Kind switch
        {
            PoolKind.Smb => (NetworkPoolSettingsViewModel)_smbSettings,
            PoolKind.Nfs => _nfsSettings,
            _ => null
        };
        if (target is null)
        {
            return;
        }

        target.Host = pool.Host ?? string.Empty;
        target.ShareOrExport = pool.ShareOrExport ?? string.Empty;
        if (target is SmbPoolSettingsViewModel smb)
        {
            smb.Username = pool.Username ?? string.Empty;
            smb.Password = string.Empty;
        }
    }

    private void SyncKindItems(PoolKind selected)
    {
        foreach (var item in KindItems)
        {
            item.IsSelected = item.Kind == selected;
        }
    }

    private static MediaPoolItem ToItem(MediaPool pool)
        => new()
        {
            Id = pool.Id,
            Kind = pool.Kind,
            Name = pool.Name,
            RootPath = pool.RootPath,
            IsDefault = pool.IsDefault,
            Host = pool.Host,
            ShareOrExport = pool.ShareOrExport,
            Username = pool.Username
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
        // A new pool starts life as an in-memory draft — nothing is persisted until Save validates the path,
        // so the library can never end up gated on a pool that points nowhere. Reuse an existing draft rather
        // than stacking up several if Add is clicked repeatedly. Drafts are always local for now.
        var draft = Pools.FirstOrDefault(p => p.IsNew);
        if (draft is null)
        {
            draft = new MediaPoolItem
            {
                Id = MediaPoolId.Generate(),
                Kind = PoolKind.LocalFolder,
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

        // A pool with no path is useless, so open the folder picker straight away to nudge the user into
        // choosing one (it fills the local body's RootPath; they still review and Save as usual).
        if (BrowseRequestedAsync is not null)
        {
            await BrowseRequestedAsync.Invoke();
        }
    }

    private async Task SavePoolAsync()
    {
        if (SelectedPool is null || string.IsNullOrWhiteSpace(EditName))
        {
            return;
        }

        var name = EditName.Trim();

        // Backstop only: SaveCommand's canExecute already enforces these per kind, so this guards against any
        // of them changing between validation and the click. Build the model to persist for the chosen kind.
        MediaPool? model;
        if (SelectedKind == PoolKind.LocalFolder)
        {
            var path = CurrentLocal?.RootPath.Trim() ?? string.Empty;
            if (!Directory.Exists(path) || FindOverlappingPoolName(path) is not null)
            {
                return;
            }

            model = BuildLocalModel(name, path);
        }
        else
        {
            if (CurrentNetwork is not { IsComplete: true } network)
            {
                return;
            }

            model = BuildNetworkModel(name, network);
        }

        // A draft is inserted for the first time; an existing pool is updated in place. Either way the service
        // publishes MediaPoolsChangedEvent, so the library tabs re-gate and the mount coordinator (re)mounts.
        if (SelectedPool.IsNew)
        {
            await _mediaPoolService.AddAsync(model);
        }
        else
        {
            await _mediaPoolService.UpdateAsync(model);
        }

        var pools = await _mediaPoolService.GetAllAsync();
        Pools.ReplaceWith(pools.Select(ToItem));

        SelectedPool = Pools.FirstOrDefault(p => p.Id == model.Id);
        StartPathValidation();
    }

    private MediaPool BuildLocalModel(string name, string path)
        => new()
        {
            Id = SelectedPool!.Id,
            Kind = PoolKind.LocalFolder,
            Name = name,
            RootPath = path,
            IsDefault = EditIsDefault
        };

    private MediaPool BuildNetworkModel(string name, NetworkPoolSettingsViewModel network)
    {
        var poolId = SelectedPool!.Id;

        // Persist the password (if the user typed one) under the pool's own key; a blank field keeps whatever
        // is already stored, so editing other fields never wipes the credential.
        if (network is SmbPoolSettingsViewModel { Password: { Length: > 0 } password })
        {
            _secretStore.Set(PoolSecretKeys.Password(poolId), password);
        }

        return new MediaPool
        {
            Id = poolId,
            Kind = network.Kind,
            Name = name,
            // RootPath is the runtime mount point, filled in by the mount coordinator — never persisted here.
            RootPath = string.Empty,
            IsDefault = EditIsDefault,
            Host = network.Host.Trim(),
            ShareOrExport = network.ShareOrExport.Trim(),
            Username = network is SmbPoolSettingsViewModel { Username: { } u } && !string.IsNullOrWhiteSpace(u)
                ? u.Trim()
                : null
        };
    }

    private async Task DeletePoolAsync()
    {
        if (SelectedPool is null)
        {
            return;
        }

        // Deleting an unsaved draft is just cancelling the add — drop it locally, nothing to remove from the
        // store, and the "keep at least one pool" rule doesn't apply.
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

        if (ConfirmDeleteRequested is not null &&
            !await ConfirmDeleteRequested(await BuildDeleteConfirmationMessageAsync(SelectedPool)))
        {
            return;
        }

        // Drop any stored credential for a network pool so a deleted pool leaves nothing behind in the secret
        // store (a no-op for a local pool, which never had one).
        _secretStore.Delete(PoolSecretKeys.Password(SelectedPool.Id));

        await _mediaPoolService.DeleteAsync(SelectedPool.Id);
        Pools.Remove(SelectedPool);
        await EnforceDefaultAsync();
        SelectedPool = Pools.FirstOrDefault();
    }

    // Totals how many library tracks the pool holds across every content contributor, and composes the delete
    // confirmation so the user sees what a hard cascade will remove before committing to it. A count of zero
    // (or no contributor) still confirms — the pool row itself is going — just without the number.
    private async Task<string> BuildDeleteConfirmationMessageAsync(MediaPoolItem pool)
    {
        var total = 0;
        foreach (var contributor in _poolContentContributors)
        {
            total += await contributor.CountTracksInPoolAsync(pool.Id);
        }

        var name = string.IsNullOrWhiteSpace(pool.Name) ? "this media pool" : $"'{pool.Name}'";
        return total == 0
            ? $"Delete {name}? This removes the pool from your library."
            : $"Delete {name}? This permanently removes {total:N0} track{(total == 1 ? "" : "s")} " +
              "from your library and cannot be undone. (Your files on disk are not deleted.)";
    }

    public void ApplyBrowsedPath(string path)
    {
        _localSettings.RootPath = path;

        // Auto-name a fresh pool after the folder the user just picked (e.g. /music/retro/Amstrad →
        // "Amstrad"), but never clobber a name they've deliberately typed over the default.
        if (string.IsNullOrWhiteSpace(EditName) || EditName == DefaultPoolName)
        {
            var folderName = DeriveNameFromPath(path);
            if (!string.IsNullOrEmpty(folderName))
            {
                EditName = folderName;
            }
        }
    }

    // The last path segment, tolerant of trailing separators (Path.GetFileName returns "" for a path ending
    // in a slash).
    private static string DeriveNameFromPath(string path)
        => Path.GetFileName(path.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));

    // The name of the first other pool the given path overlaps, or null if it stands clear. Overlap is
    // symmetric: an equal path, a path nested in a pool, or a path a pool is nested in all count, because any
    // of them would make a scan visit the same files under two pools.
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

    // Canonicalise for comparison: resolve to a full path and drop any trailing separator. Returns empty for
    // blank or malformed input so callers treat it as "nothing to compare".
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

    // Reorders the live collection in place to the shared display order without rebuilding it, so the
    // selected item's identity is preserved.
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