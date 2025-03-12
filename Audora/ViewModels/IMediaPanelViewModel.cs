// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Collections.ObjectModel;
using System.Windows.Input;

namespace Audora.ViewModels;

public interface IMediaPanelViewModel
{
    string ViewName { get; }
    
    MediaPanel MediaPanelType { get; }
    
    AlbumListSortMode SortMode { get; set; }
    
    ObservableCollection<AlbumViewModel> Albums { get; }
    
    string? OperationInfo { get; }

    public ICommand ChangeSortModeCommand { get; }

    public ICommand ScanForMediaCommand { get; }

    public void GetItemsFromDb();
    
    public void PerformSearch(string query);
}