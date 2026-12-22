// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core;
using Aurena.Core.Abstractions;
using Aurena.Core.Extensions;
using Aurena.UI.Icons;
using IconPacks.Avalonia.PhosphorIcons;
using Microsoft.Extensions.Logging;

namespace Aurena.UI.TrackList;

// "Locate file in file system" — the file-level counterpart to a collection's folder reveal, contributed
// host-side to every details track list so an album track and a retro subsong both get it (and, by the same
// contract, any file-backed track seen in a playlist or the queue). Only IFileTrack rows offer it: a plain
// ITrack (a streaming/URL track) has no local file, and IMediaPoolService.ResolvePath passes it through
// unchanged, so gating on IFileTrack keeps the entry off tracks it could not reveal.
internal sealed class RevealTrackFileAction(
    IMediaPoolService mediaPoolService,
    ILogger<RevealTrackFileAction> logger) : ITrackContextAction
{
    public string Label => "Locate file in file system";

    // The same folder glyph the collection-level "Locate in file system" uses, so the two reveals read as a pair.
    public IconDescriptor? IconKind => PackIconPhosphorIconsKind.FolderOpen;

    // Last in the row menu: revealing the file on disk is an occasional utility, below playback and navigation.
    public int Order => 100;

    public bool CanExecute(TrackActionContext context) => context.Track is IFileTrack;

    public void Execute(TrackActionContext context)
    {
        var path = mediaPoolService.ResolvePath(context.Track);
        try
        {
            // Only ever reveal a fully-resolved absolute path — a relative path means the pool went missing, and
            // revealing it would target the process CWD. If the exact file has since gone, fall back to its
            // containing folder so the user still lands beside where it was.
            if (Path.IsPathRooted(path) && File.Exists(path))
            {
                FileUtilities.RevealInFileManager(path);
            }
            else if (Path.GetDirectoryName(path) is { Length: > 0 } folder && Directory.Exists(folder))
            {
                FileUtilities.OpenFolder(folder);
            }
        }
        catch (Exception ex)
        {
            logger.LogUiOperationFailed("reveal track file", ex);
        }
    }
}