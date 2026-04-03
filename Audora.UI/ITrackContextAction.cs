// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Core.Models;

namespace Audora.UI;

public interface ITrackContextAction
{
    string Label { get; }
    bool CanExecute(Track track);
    void Execute(Track track);
}
