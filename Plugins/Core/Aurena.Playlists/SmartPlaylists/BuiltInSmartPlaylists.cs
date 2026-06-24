// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Security.Cryptography;
using System.Text;
using Aurena.Core.SmartPlaylists;
using Aurena.Core.TypedIds;
using Aurena.Playlists.Data.Models;

namespace Aurena.Playlists.SmartPlaylists;

// The predefined smart playlists, expressed with the same query model as user playlists — they are just
// definitions the app ships. Surfaced read-only and never persisted; the user can copy one to get an
// editable starting point. Each gets a stable id derived from its name so it keeps its identity across
// sessions.
internal sealed class BuiltInSmartPlaylists
{
    // The stable ids of every built-in, derived once. Used to recognise a built-in by id even when its
    // transient IsBuiltIn flag was lost — a built-in that was once persisted (e.g. an older build saved
    // one) comes back from the database as an ordinary row, and matching on id re-establishes that it is
    // system-generated so it can't be renamed or deleted.
    private HashSet<PlaylistId>? _ids;

    public bool IsBuiltIn(PlaylistId id) => (_ids ??= CreateAll().Select(p => p.Id).ToHashSet()).Contains(id);

    // Fresh instances each call: materialisation mutates PlaylistTracks, so built-ins must not share state.
    public IReadOnlyList<Playlist> CreateAll()
    {
        return
        [
            Build("Most Played",
                new SmartPlaylistDefinition(RuleGroup.Empty(),
                    [new SortDefinition(TrackProperty.PlayCount, true)], 100)),

            Build("Recently Played",
                new SmartPlaylistDefinition(
                    Group(new Rule(TrackProperty.LastPlayed, FilterOperator.WithinLast,
                        new RelativeDateValue(30, DateUnit.Days))),
                    [new SortDefinition(TrackProperty.LastPlayed, true)], 100)),

            Build("Never Played",
                new SmartPlaylistDefinition(
                    Group(new Rule(TrackProperty.PlayCount, FilterOperator.Equals, new NumberValue(0))),
                    [new SortDefinition(TrackProperty.DateAdded, true)], 100)),

            Build("Highest Rated",
                new SmartPlaylistDefinition(
                    Group(new Rule(TrackProperty.Rating, FilterOperator.GreaterThanOrEqual, new NumberValue(4))),
                    [new SortDefinition(TrackProperty.Rating, true)], 100)),

            Build("Forgotten Favourites",
                new SmartPlaylistDefinition(
                    Group(
                        new Rule(TrackProperty.Rating, FilterOperator.GreaterThanOrEqual, new NumberValue(4)),
                        new Rule(TrackProperty.LastPlayed, FilterOperator.NotWithinLast,
                            new RelativeDateValue(6, DateUnit.Months))),
                    [new SortDefinition(TrackProperty.Rating, true)], 100)),

            Build("Recently Added",
                new SmartPlaylistDefinition(
                    Group(new Rule(TrackProperty.DateAdded, FilterOperator.WithinLast,
                        new RelativeDateValue(14, DateUnit.Days))),
                    [new SortDefinition(TrackProperty.DateAdded, true)], 100))
        ];
    }

    private static RuleGroup Group(params QueryNode[] rules)
    {
        return new RuleGroup(LogicalOperator.And, rules);
    }

    private static Playlist Build(string name, SmartPlaylistDefinition definition)
    {
        return new Playlist(name)
        {
            Id = StableId(name),
            DefinitionJson = SmartPlaylistSerializer.Serialize(definition),
            IsBuiltIn = true
        };
    }

    private static PlaylistId StableId(string name)
    {
        var hash = MD5.HashData(Encoding.UTF8.GetBytes("builtin-smart:" + name));
        return (PlaylistId)new Guid(hash);
    }
}