// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Aurena.Core.Platforms;
using Aurena.Extensibility;
using IconPacks.Avalonia.PhosphorIcons;
using RetroFormats.Plugin.Data.Models;
using RetroFormats.Plugin.Library;

namespace RetroFormats.Plugin.Search;

// Contributes retro collection and subsong hits to the host's unified global search. Finds matches through
// the same fast index the in-app search uses (RetroMediaLibrary), then maps them to GlobalSearchResults; the
// host merges and ranks across all providers, so this one neither sorts nor scores across sources.
internal sealed class RetroGlobalSearchProvider(RetroMediaLibrary library) : IGlobalSearchProvider
{
    // A collection row's badge is a "kind" label (a retro collection has no single file format), so a
    // collection result is badged "Retro" — distinguishing it in the merged list from a subsong row, which
    // is badged with its actual chiptune format.
    private const string CollectionFormat = "Retro";

    // The retro tab's identity glyph, shown on a coverless collection tile in global search (as the Retro
    // library grid does for its imageless tiles).
    private static readonly string CollectionIcon = nameof(PackIconPhosphorIconsKind.Cpu);

    public async Task<IReadOnlyList<GlobalSearchResult>> SearchAsync(
        string query, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(query))
        {
            return [];
        }

        var results = await library.SearchForResultsAsync(query);
        return Map(results);
    }

    // A collection hit opens the collection with no focused track; a subsong hit opens its collection focused
    // on the track, badged with the chiptune format and disambiguated by subsong number (as the in-app
    // retro search shows).
    internal static IReadOnlyList<GlobalSearchResult> Map(RetroSearchResults results)
    {
        var mapped = new List<GlobalSearchResult>(results.Collections.Length + results.Tracks.Length);

        foreach (var collection in results.Collections)
        {
            mapped.Add(new GlobalSearchResult
            {
                Title = RetroCollectionNaming.DisplayName(collection.CustomName, collection.Name),
                Subtitle = collection.CustomArtist,
                Format = CollectionFormat,
                CollectionId = (Guid)collection.Id,
                FallbackIcon = CollectionIcon,
            });
        }

        foreach (var result in results.Tracks)
        {
            var track = result.Track;
            mapped.Add(new GlobalSearchResult
            {
                Title = $"{track.CustomName ?? track.DisplayFileName} ({track.SubsongIndex + 1})",
                Subtitle = RetroCollectionNaming.DisplayName(result.Collection.CustomName, result.Collection.Name),
                Format = track.Format,
                // The machine, when known — ".ay" alone can't tell an Amstrad tune from a Spectrum one, so
                // carry the same platform pill the retro track list shows (null for formats with one machine).
                SecondaryBadge = track.Platform != ComputerPlatform.Unknown
                    ? ComputerPlatformAliases.ShortName(track.Platform)
                    : null,
                CollectionId = (Guid)result.Collection.Id,
                FocusTrackId = track.Id,
            });
        }

        return mapped;
    }
}
