// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Models;

namespace Aurena.UI.Editors;

/// <summary>
///     Base for the per-<see cref="PoolKind" /> settings body shown in the media-pool editor. The editor
///     hosts exactly one at a time in an <c>AnimatedHeightContentControl</c>, swapping it when the selected
///     pool kind changes — the same shape as the encoding-profiles format selector. Kind-specific inputs
///     (a folder path for local, host/share for a network pool) live on the concrete subclass.
/// </summary>
public abstract class PoolTypeSettingsViewModel : ViewModelBase
{
    public abstract PoolKind Kind { get; }
}