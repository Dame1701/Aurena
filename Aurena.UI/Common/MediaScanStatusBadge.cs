// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.MediaLibrary;
using Avalonia;
using Avalonia.Controls.Primitives;

namespace Aurena.UI.Common;

/// <summary>
///     The small "New" / "Updated" pill shown on a media-scan found-list row.  Driven entirely by
///     <see cref="Status" />; the label text and colour are defined once in the template
///     (Themes/Controls/MediaScanStatusBadge.axaml) so every scanner's badge matches.
/// </summary>
public class MediaScanStatusBadge : TemplatedControl
{
    public static readonly StyledProperty<MediaScanItemStatus> StatusProperty =
        AvaloniaProperty.Register<MediaScanStatusBadge, MediaScanItemStatus>(nameof(Status));

    public MediaScanItemStatus Status
    {
        get => GetValue(StatusProperty);
        set => SetValue(StatusProperty, value);
    }
}