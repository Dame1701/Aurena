// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Windows.Input;
using Aurena.UI.Icons;
using Avalonia;
using Avalonia.Controls.Primitives;

namespace Aurena.UI.Common;

/// <summary>
///     The shared "nothing to show yet" page for the media library tabs (albums, retro
///     modules, podcasts).  It resolves to one of two states so every tab behaves the same
///     when the library is empty:
///     <list type="bullet">
///         <item>
///             <b>No media pool</b> (<see cref="HasMediaPool" /> false): a prompt to create a
///             pool plus an "Open Media Pools" button wired to <see cref="OpenMediaPoolsCommand" />.
///             Pools are the prerequisite for any content, so this takes priority.
///         </item>
///         <item>
///             <b>Pool but no content</b> (<see cref="HasMediaPool" /> true, <see cref="HasContent" />
///             false): the per-tab <see cref="ContentHeading" /> / <see cref="ContentIcon" /> with an
///             optional scan button (<see cref="ScanCommand" />).  A tab with nothing to invite here
///             (podcasts) simply leaves <see cref="ContentHeading" /> empty and shows nothing once a
///             pool exists.
///         </item>
///     </list>
///     When <see cref="HasContent" /> is true the whole control collapses, so it can sit as an
///     overlay over the (empty) grid without gating the populated case.  It also stays collapsed
///     while <see cref="Loading" /> is true: the library grids populate a beat after the tab is
///     shown (the load is async), so neither prompt should flash over a library that is merely
///     mid-load.
/// </summary>
public class LibraryEmptyState : TemplatedControl
{
    public static readonly StyledProperty<bool> HasMediaPoolProperty =
        AvaloniaProperty.Register<LibraryEmptyState, bool>(nameof(HasMediaPool));

    public static readonly StyledProperty<bool> LoadingProperty =
        AvaloniaProperty.Register<LibraryEmptyState, bool>(nameof(Loading));

    public static readonly StyledProperty<bool> HasContentProperty =
        AvaloniaProperty.Register<LibraryEmptyState, bool>(nameof(HasContent));

    public static readonly StyledProperty<ICommand?> OpenMediaPoolsCommandProperty =
        AvaloniaProperty.Register<LibraryEmptyState, ICommand?>(nameof(OpenMediaPoolsCommand));

    // Not nullable: the template hands this straight to EmptyState.Icon, which (like AppIcon.Kind) takes a
    // non-nullable IconDescriptor. A tab that shows no content state at all — Podcasts, which has no scan to
    // invite — simply never sets it, and the default descriptor rides along into a template branch that is
    // never visible. Declared nullable, that same tab bound a null the target type cannot convert, and every
    // load logged a binding error for an icon nothing was going to draw.
    public static readonly StyledProperty<IconDescriptor> ContentIconProperty =
        AvaloniaProperty.Register<LibraryEmptyState, IconDescriptor>(nameof(ContentIcon));

    public static readonly StyledProperty<string> ContentHeadingProperty =
        AvaloniaProperty.Register<LibraryEmptyState, string>(nameof(ContentHeading), string.Empty);

    public static readonly StyledProperty<string> ContentDescriptionProperty =
        AvaloniaProperty.Register<LibraryEmptyState, string>(nameof(ContentDescription), string.Empty);

    public static readonly StyledProperty<ICommand?> ScanCommandProperty =
        AvaloniaProperty.Register<LibraryEmptyState, ICommand?>(nameof(ScanCommand));

    public static readonly StyledProperty<string> ScanButtonTextProperty =
        AvaloniaProperty.Register<LibraryEmptyState, string>(nameof(ScanButtonText), "Scan Media Pools");

    public static readonly DirectProperty<LibraryEmptyState, bool> ShowNoPoolStateProperty =
        AvaloniaProperty.RegisterDirect<LibraryEmptyState, bool>(nameof(ShowNoPoolState), o => o.ShowNoPoolState);

    public static readonly DirectProperty<LibraryEmptyState, bool> ShowContentStateProperty =
        AvaloniaProperty.RegisterDirect<LibraryEmptyState, bool>(nameof(ShowContentState), o => o.ShowContentState);

    public static readonly DirectProperty<LibraryEmptyState, bool> ShowScanButtonProperty =
        AvaloniaProperty.RegisterDirect<LibraryEmptyState, bool>(nameof(ShowScanButton), o => o.ShowScanButton);

    public bool HasMediaPool
    {
        get => GetValue(HasMediaPoolProperty);
        set => SetValue(HasMediaPoolProperty, value);
    }

    // True while the tab's first library load is still in flight. Suppresses both empty states so the
    // page stays blank until the load settles, rather than flashing a prompt over an incoming library.
    public bool Loading
    {
        get => GetValue(LoadingProperty);
        set => SetValue(LoadingProperty, value);
    }

    public bool HasContent
    {
        get => GetValue(HasContentProperty);
        set => SetValue(HasContentProperty, value);
    }

    public ICommand? OpenMediaPoolsCommand
    {
        get => GetValue(OpenMediaPoolsCommandProperty);
        set => SetValue(OpenMediaPoolsCommandProperty, value);
    }

    public IconDescriptor ContentIcon
    {
        get => GetValue(ContentIconProperty);
        set => SetValue(ContentIconProperty, value);
    }

    public string ContentHeading
    {
        get => GetValue(ContentHeadingProperty);
        set => SetValue(ContentHeadingProperty, value);
    }

    public string ContentDescription
    {
        get => GetValue(ContentDescriptionProperty);
        set => SetValue(ContentDescriptionProperty, value);
    }

    public ICommand? ScanCommand
    {
        get => GetValue(ScanCommandProperty);
        set => SetValue(ScanCommandProperty, value);
    }

    public string ScanButtonText
    {
        get => GetValue(ScanButtonTextProperty);
        set => SetValue(ScanButtonTextProperty, value);
    }

    // No pool means no content is possible, so the pool prompt simply tracks pool absence — but never
    // while still loading, or it flashes before the pool status resolves.
    public bool ShowNoPoolState => !Loading && !HasMediaPool;

    // Only when a pool exists, the library is empty, and the tab actually has something to say — and the
    // load has settled, so an incoming library never briefly shows the "scan your pools" invitation.
    public bool ShowContentState =>
        !Loading && HasMediaPool && !HasContent && !string.IsNullOrEmpty(ContentHeading);

    public bool ShowScanButton => ScanCommand is not null;

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);

        if (change.Property == HasMediaPoolProperty ||
            change.Property == HasContentProperty ||
            change.Property == ContentHeadingProperty ||
            change.Property == LoadingProperty)
        {
            RaisePropertyChanged(ShowNoPoolStateProperty, !ShowNoPoolState, ShowNoPoolState);
            RaisePropertyChanged(ShowContentStateProperty, !ShowContentState, ShowContentState);
        }

        if (change.Property == ScanCommandProperty)
        {
            RaisePropertyChanged(ShowScanButtonProperty, !ShowScanButton, ShowScanButton);
        }
    }
}