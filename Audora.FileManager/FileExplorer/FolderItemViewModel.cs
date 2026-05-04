// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Reactive;
using Audora.UI;
using Audora.UI.Icons;
using Audora.UI.Utilities;
using Material.Icons;
using ReactiveUI;

namespace Audora.FileManager.FileExplorer;

public class FolderItemViewModel : ReactiveObject
{
    public FolderItemViewModel(string name, string fullPath, MediaPoolItem? pool, bool isMediaPool,
        Action<FolderItemViewModel> onNavigate)
    {
        Name = name;
        FullPath = fullPath;
        Pool = pool;
        IsMediaPool = isMediaPool;
        NavigateCommand = ReactiveCommand.Create(() => onNavigate(this));
        RevealCommand = ReactiveCommand.Create(() => FileUtilities.OpenFolder(FullPath));
    }

    public string Name { get; }
    public string FullPath { get; }
    public MediaPoolItem? Pool { get; }
    public bool IsMediaPool { get; }

    public IconDescriptor FolderIcon => IsMediaPool ? MaterialIconKind.Harddisk : MaterialIconKind.Folder;

    public ReactiveCommand<Unit, Unit> NavigateCommand { get; }
    public ReactiveCommand<Unit, Unit> RevealCommand { get; }
}