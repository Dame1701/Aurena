// --------------------------------------------------------------
//  Copyright (c) 2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Windows.Input;
using Avalonia;
using Avalonia.Controls.Primitives;
using Aurena.UI.Icons;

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
///     overlay over the (empty) grid without gating the populated case.
/// </summary>
public class LibraryEmptyState : TemplatedControl
{
    public static readonly StyledProperty<bool> HasMediaPoolProperty =
        AvaloniaProperty.Register<LibraryEmptyState, bool>(nameof(HasMediaPool));

    public static readonly StyledProperty<bool> HasContentProperty =
        AvaloniaProperty.Register<LibraryEmptyState, bool>(nameof(HasContent));

    public static readonly StyledProperty<ICommand?> OpenMediaPoolsCommandProperty =
        AvaloniaProperty.Register<LibraryEmptyState, ICommand?>(nameof(OpenMediaPoolsCommand));

    public static readonly StyledProperty<IconDescriptor?> ContentIconProperty =
        AvaloniaProperty.Register<LibraryEmptyState, IconDescriptor?>(nameof(ContentIcon));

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

    public IconDescriptor? ContentIcon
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

    // No pool means no content is possible, so the pool prompt simply tracks pool absence.
    public bool ShowNoPoolState => !HasMediaPool;

    // Only when a pool exists, the library is empty, and the tab actually has something to say.
    public bool ShowContentState => HasMediaPool && !HasContent && !string.IsNullOrEmpty(ContentHeading);

    public bool ShowScanButton => ScanCommand is not null;

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);

        if (change.Property == HasMediaPoolProperty ||
            change.Property == HasContentProperty ||
            change.Property == ContentHeadingProperty)
        {
            RaisePropertyChanged(ShowNoPoolStateProperty, !ShowNoPoolState, ShowNoPoolState);
            RaisePropertyChanged(ShowContentStateProperty, !ShowContentState, ShowContentState);
        }
        else if (change.Property == ScanCommandProperty)
        {
            RaisePropertyChanged(ShowScanButtonProperty, !ShowScanButton, ShowScanButton);
        }
    }
}
