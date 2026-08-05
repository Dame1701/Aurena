// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using System.Windows.Input;
using Aurena.Extensibility;
using Aurena.UI;
using Aurena.UI.Icons;
using ReactiveUI;

namespace Aurena;

// A collection-level global-search hit (album, retro collection, podcast feed) shown as an artwork grid tile
// above the track results. It pairs the underlying GlobalSearchResult with the shared artwork handle its
// owning plugin resolved — null when the collection has no cached art, which drops the tile's HasArtwork so
// the placeholder backing shows through — and exposes parameterless open/play commands so the shared
// CollectionTile (which passes no command parameter) can still drive the host's deferred single-click-open /
// double-click-play for this specific result.
internal sealed class SearchCollectionTile
{
    private readonly GlobalSearchResult _result;

    public SearchCollectionTile(
        GlobalSearchResult result,
        AlbumIdAndService? artwork,
        Action<GlobalSearchResult> open,
        Action<GlobalSearchResult> play)
    {
        _result = result;
        Artwork = artwork;

        var fallbackIcon = IconDescriptor.FromPhosphorName(result.FallbackIcon);
        FallbackIcon = fallbackIcon ?? default;
        // Show the source's identity glyph only for a coverless tile that supplied one — a tile with real art
        // shows the art, and one with neither stays a blank card exactly as before.
        ShowFallbackIcon = artwork is null && fallbackIcon is not null;

        OpenCommand = ReactiveCommand.Create(() => open(result));
        PlayCommand = ReactiveCommand.Create(() => play(result));
    }

    public string Title => _result.Title;

    public string? Subtitle => _result.Subtitle;

    // The album cover-art handle the owning plugin resolved, or null when the collection has no cached art.
    public AlbumIdAndService? Artwork { get; }

    // True only when there is a real image to show; drops the opaque backing card so faded art reveals the
    // skin surface behind it, exactly as the Albums/Retro tabs do.
    public bool HasArtwork => Artwork is not null;

    // The contributing source's identity glyph, drawn over the (empty) artwork card of a coverless tile — the
    // same treatment the Retro tab gives its imageless tiles. Meaningful only when ShowFallbackIcon is true.
    public IconDescriptor FallbackIcon { get; }

    // True when this is a coverless tile whose source supplied an identity glyph to show in place of a blank
    // card.
    public bool ShowFallbackIcon { get; }

    // Single-click: opens the collection (deferred so a double-click can pre-empt it — see the host VM).
    public ICommand OpenCommand { get; }

    // Double-click: opens the collection and starts it playing from the top.
    public ICommand PlayCommand { get; }
}