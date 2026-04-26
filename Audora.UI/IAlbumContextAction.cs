// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Core.Models;

namespace Audora.UI;

public interface IAlbumContextAction
{
    string Label { get; }
    bool CanExecute(AlbumContextInfo album);
    void Execute(AlbumContextInfo album);
}
