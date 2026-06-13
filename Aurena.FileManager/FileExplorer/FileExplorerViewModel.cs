// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Collections.ObjectModel;
using System.Reactive;
using Aurena.Core;
using Aurena.Core.Models;
using Aurena.UI.Threading;
using Avalonia.Threading;
using ReactiveUI;

namespace Aurena.FileManager.FileExplorer;

public class FileExplorerViewModel : ReactiveObject
{
    private static readonly HashSet<string> AudioExtensions =
        [".mp3", ".flac", ".ogg", ".m4a", ".aac", ".wav", ".wma", ".opus"];

    private readonly IMediaPoolService _mediaPoolService;
    private readonly IDispatcher _dispatcher;

    public FileExplorerViewModel(IMediaPoolService mediaPoolService, IDispatcher dispatcher)
    {
        _mediaPoolService = mediaPoolService;
        _dispatcher = dispatcher;

        NavigateIntoCommand = ReactiveCommand.Create<FolderItemViewModel>(NavigateInto);
        NavigateUpCommand = ReactiveCommand.Create(NavigateUp,
            this.WhenAnyValue(x => x.IsAtRoot, root => !root));
    }

    public ObservableCollection<BreadcrumbItem> BreadcrumbPath { get; } = [];
    public ObservableCollection<FolderItemViewModel> CurrentFolders { get; } = [];
    public ObservableCollection<FileItemViewModel> CurrentFiles { get; } = [];

    public bool IsAtRoot
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    } = true;

    public bool HasFolders
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public bool HasFiles
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public ReactiveCommand<FolderItemViewModel, Unit> NavigateIntoCommand { get; }
    public ReactiveCommand<Unit, Unit> NavigateUpCommand { get; }

    public async Task LoadRootAsync()
    {
        var pools = await _mediaPoolService.GetAllAsync();

        await _dispatcher.InvokeAsync(() =>
        {
            CurrentFolders.Clear();
            CurrentFiles.Clear();
            BreadcrumbPath.Clear();
            BreadcrumbPath.Add(new BreadcrumbItem("Media Pools", null, null));
            IsAtRoot = true;
            HasFiles = false;

            foreach (var pool in pools)
            {
                CurrentFolders.Add(new FolderItemViewModel(
                    pool.Name, pool.RootPath, pool, true,
                    NavigateInto));
            }

            HasFolders = CurrentFolders.Count > 0;
        });
    }

    public void NavigateToBreadcrumb(BreadcrumbItem item)
    {
        if (item.FullPath is null)
        {
            _ = Task.Run(LoadRootAsync);
            return;
        }

        var idx = BreadcrumbPath.IndexOf(item);
        while (BreadcrumbPath.Count > idx + 1)
        {
            BreadcrumbPath.RemoveAt(BreadcrumbPath.Count - 1);
        }

        IsAtRoot = false;
        _ = Task.Run(() => LoadDirectoryAsync(item.FullPath, item.Pool));
    }

    private void NavigateInto(FolderItemViewModel folder)
    {
        BreadcrumbPath.Add(new BreadcrumbItem(folder.Name, folder.FullPath, folder.Pool));
        IsAtRoot = false;
        _ = Task.Run(() => LoadDirectoryAsync(folder.FullPath, folder.Pool));
    }

    private void NavigateUp()
    {
        if (BreadcrumbPath.Count <= 1)
        {
            _ = Task.Run(LoadRootAsync);
            return;
        }

        BreadcrumbPath.RemoveAt(BreadcrumbPath.Count - 1);

        var parent = BreadcrumbPath.LastOrDefault();
        if (parent is null || parent.FullPath is null)
        {
            _ = Task.Run(LoadRootAsync);
            return;
        }

        IsAtRoot = false;
        _ = Task.Run(() => LoadDirectoryAsync(parent.FullPath, parent.Pool));
    }

    private async Task LoadDirectoryAsync(string path, MediaPool? pool)
    {
        List<FolderItemViewModel> folders;
        List<FileItemViewModel> files;

        try
        {
            folders = Directory.GetDirectories(path)
                .Where(d => Path.GetFileName(d) is not ['.', ..])
                .OrderBy(Path.GetFileName)
                .Select(d => new FolderItemViewModel(
                    Path.GetFileName(d)!, d, pool, false,
                    NavigateInto))
                .ToList();

            files = Directory.GetFiles(path)
                .Where(f => AudioExtensions.Contains(Path.GetExtension(f).ToLowerInvariant()))
                .OrderBy(Path.GetFileName)
                .Select(f => new FileItemViewModel(f, _dispatcher))
                .ToList();
        }
        catch
        {
            folders = [];
            files = [];
        }

        await _dispatcher.InvokeAsync(() =>
        {
            CurrentFolders.Clear();
            foreach (var dir in folders)
            {
                CurrentFolders.Add(dir);
            }

            CurrentFiles.Clear();
            foreach (var file in files)
            {
                CurrentFiles.Add(file);
            }

            HasFolders = CurrentFolders.Count > 0;
            HasFiles = CurrentFiles.Count > 0;
        });
    }
}