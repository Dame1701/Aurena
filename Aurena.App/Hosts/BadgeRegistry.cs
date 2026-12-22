// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Extensibility;

namespace Aurena;

// The host's single badge store. Aggregates every plugin's IBadgeCatalogContributor at construction into one
// keyed catalogue, so the whole cross-plugin badge vocabulary is resolvable without touching the library. A
// plugin owns its file types; this is pure mechanism — aggregate, look up, and fall back for an extension no
// plugin declared. Immutable after construction, so it is safe to share as a singleton across threads.
internal sealed class BadgeRegistry : IBadgeRegistry
{
    private readonly IReadOnlyDictionary<string, MediaBadge> _byKey;

    public BadgeRegistry(IEnumerable<IBadgeCatalogContributor> contributors)
    {
        // De-duplicate by Key: file formats are owned one plugin each and platforms/kinds are plugin-specific,
        // so a collision is not expected — but if two plugins declare a shared format, keep one, not two.
        var byKey = new Dictionary<string, MediaBadge>(StringComparer.OrdinalIgnoreCase);
        foreach (var contributor in contributors)
        {
            foreach (var badge in contributor.KnownBadges)
            {
                byKey[badge.Key] = badge;
            }
        }

        _byKey = byKey;
        All = byKey.Values.ToArray();
    }

    public IReadOnlyList<MediaBadge> All { get; }

    public IReadOnlyList<MediaBadge> InCategory(BadgeCategory category)
        => All.Where(badge => badge.Category == category).ToArray();

    public bool TryGet(string key, out MediaBadge badge)
        => _byKey.TryGetValue(key, out badge!);

    public MediaBadge ForFileExtension(string filePathOrExtension)
    {
        // A bare extension with no dot ("flac") has no Path extension of its own, so fall back to the whole
        // string; a path or dotted extension resolves through Path.GetExtension as usual.
        var ext = Path.GetExtension(filePathOrExtension);
        if (string.IsNullOrEmpty(ext))
        {
            ext = filePathOrExtension;
        }

        var key = ext.TrimStart('.').ToLowerInvariant();
        return _byKey.TryGetValue(key, out var badge) && badge.Category == BadgeCategory.FileFormat
            ? badge
            : new MediaBadge
            {
                Key = key,
                Label = key.ToUpperInvariant(),
                Category = BadgeCategory.FileFormat
            };
    }
}