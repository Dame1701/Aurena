// --------------------------------------------------------------
//  Copyright (c) 2025-2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.Core.Models;
using Audora.Core.TypedIds;

namespace Audora.UI;

public interface IPluginDetailsViewModel
{
    /// <summary>
    ///     Loads and displays a collection in this detail view. Called directly by the media host as
    ///     the load step of a single navigation operation (see OpenCollectionEvent), so the host can
    ///     sequence load-then-show and the view is never shown holding a stale collection. Runs on the
    ///     UI thread. Implementations ignore collections they do not own.
    /// </summary>
    void ShowCollection(TrackCollection collection, TrackId? focusTrackId);
}
