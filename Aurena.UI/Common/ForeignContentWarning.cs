// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core;

namespace Aurena.UI.Common;

/// <summary>
///     What the delete confirmation says when the collection's folder also holds files the collection does
///     not own — another plugin's media, or the user's own. Absent when the folder holds only ours, which is
///     the ordinary case and warrants no warning at all.
/// </summary>
/// <param name="Message">The warning shown above the extra option.</param>
/// <param name="DeleteEverythingLabel">The label on the option that widens the delete to the whole folder.</param>
public sealed record ForeignContentWarning(string Message, string DeleteEverythingLabel)
{
    /// <summary>
    ///     Phrases <paramref name="report" /> for a collection the user calls a <paramref name="collectionNoun" />
    ///     ("album", "collection"). Null when there is nothing foreign to warn about. One place for the wording
    ///     so both plugins warn in the same voice, differing only in the noun.
    /// </summary>
    public static ForeignContentWarning? For(FolderContentReport report, string collectionNoun)
    {
        if (!report.HasForeignContent)
        {
            return null;
        }

        var count = report.ForeignFileCount;
        var files = count == 1 ? "file" : "files";
        var examples = report.SampleNames.IsDefaultOrEmpty
            ? string.Empty
            : $" ({string.Join(", ", report.SampleNames)}{(count > report.SampleNames.Length ? ", …" : string.Empty)})";

        return new ForeignContentWarning(
            $"This folder also holds {count} {files} that are not part of this {collectionNoun}{examples}. "
            + $"They will be left where they are, along with the folder itself.",
            $"Delete the whole folder, including the {count} unrelated {files}");
    }
}
