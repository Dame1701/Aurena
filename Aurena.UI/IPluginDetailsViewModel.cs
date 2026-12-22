// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Models;
using Aurena.Core.TypedIds;

namespace Aurena.UI;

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