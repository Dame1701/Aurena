// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Avalonia;
using Avalonia.Controls.Primitives;

namespace Aurena.UI.Common;

/// <summary>
///     The app's "working on it" wait animation: a subtle accent ring that fades up while
///     <see cref="IsLoading" /> is true and fades away when it clears. One control so every wait reads the
///     same — the library tabs' first load, and the global search's fan-out to its providers.
///     <para>
///         The fade is what makes it usable for short waits too: a search that answers in a few tens of
///         milliseconds never reaches full opacity, so a quick result doesn't flash a spinner at the user,
///         while a slow one settles into a steady ring. The ring's spin timer is keyed on the same flag, so
///         an idle host costs nothing.
///     </para>
///     <para>
///         It draws nothing but the ring, so hosts overlay it on whatever is (not yet) there rather than
///         reserving space for it.
///     </para>
/// </summary>
public class LoadingSpinner : TemplatedControl
{
    public static readonly StyledProperty<bool> IsLoadingProperty =
        AvaloniaProperty.Register<LoadingSpinner, bool>(nameof(IsLoading));

    public bool IsLoading
    {
        get => GetValue(IsLoadingProperty);
        set => SetValue(IsLoadingProperty, value);
    }
}
