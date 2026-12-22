// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Runtime.Versioning;
using Microsoft.VisualBasic.FileIO;

namespace Aurena.Infrastructure.Data.Services;

/// <summary>
///     The Windows <see cref="ITrashService" />: sends the path to the Recycle Bin via
///     <see cref="Microsoft.VisualBasic.FileIO.FileSystem" />. Despite the namespace this is a plain .NET
///     runtime assembly callable from C#; the type wraps the Win32 shell file operation Explorer itself uses, so
///     the item lands in the Recycle Bin with proper restore metadata — no P/Invoke of our own.
/// </summary>
[SupportedOSPlatform("windows")]
internal sealed class WindowsTrashService : ITrashService
{
    public Task MoveToTrashAsync(string path, CancellationToken cancellationToken = default)
    {
        // FileSystem needs to know file vs directory; it throws on failure, which is the contract FileRemover wants.
        if (Directory.Exists(path))
        {
            FileSystem.DeleteDirectory(path, UIOption.OnlyErrorDialogs, RecycleOption.SendToRecycleBin);
        }
        else
        {
            FileSystem.DeleteFile(path, UIOption.OnlyErrorDialogs, RecycleOption.SendToRecycleBin);
        }

        return Task.CompletedTask;
    }
}