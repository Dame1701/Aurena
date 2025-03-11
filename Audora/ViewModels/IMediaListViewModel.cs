// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Collections.ObjectModel;
using System.Windows.Input;

namespace Audora.ViewModels;

public interface IMediaListViewModel
{
    string ViewName { get; }
    
    AlbumListSortMode SortMode { get; set; }
    
    ObservableCollection<AlbumViewModel> Albums { get; }
    
    string SearchText { get; set; }
    
    string? SearchInfo { get; }

    public ICommand ChangeSortModeCommand { get; }

    public ICommand ScanForMediaCommand { get; }
}