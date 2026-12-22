// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.MediaLibrary;
using Aurena.Core.Models;
using Aurena.Core.TypedIds;
using Aurena.Infrastructure.Data.Services;

namespace Aurena.Tests.Infrastructure;

// The default pool storage's reachability probe encodes the offline-vs-invalid distinction NAS support turns
// on: a network pool that isn't mounted is Offline (preserved, scan deferred), while a Local Folder pointing
// nowhere is the one genuine error.
public sealed class FileSystemPoolStorageTests : IDisposable
{
    private readonly FileSystemPoolStorage _storage = new();
    private readonly List<string> _tempDirs = [];

    public void Dispose()
    {
        foreach (var dir in _tempDirs.Where(Directory.Exists))
        {
            Directory.Delete(dir, true);
        }
    }

    private string NewTempDir()
    {
        var dir = Path.Combine(Path.GetTempPath(), $"aurena-storage-{Guid.NewGuid():N}");
        Directory.CreateDirectory(dir);
        _tempDirs.Add(dir);
        return dir;
    }

    [Fact]
    public void ExistingRoot_IsOnline_RegardlessOfKind()
    {
        var pool = new MediaPool
        {
            Kind = PoolKind.Smb,
            RootPath = NewTempDir()
        };

        Assert.Equal(PoolReachability.Online, _storage.ProbeReachability(pool));
    }

    [Fact]
    public void UnmountedNetworkPool_IsOffline_NotInvalid()
    {
        // A network pool whose mount point isn't present (not mounted right now) is offline, not broken.
        var pool = new MediaPool
        {
            Kind = PoolKind.Nfs,
            RootPath = Path.Combine(Path.GetTempPath(), $"aurena-absent-{Guid.NewGuid():N}")
        };

        Assert.Equal(PoolReachability.Offline, _storage.ProbeReachability(pool));
    }

    [Fact]
    public void MissingLocalFolder_IsInvalid()
    {
        var pool = new MediaPool
        {
            Id = MediaPoolId.Generate(),
            Kind = PoolKind.LocalFolder,
            RootPath = Path.Combine(Path.GetTempPath(), $"aurena-absent-{Guid.NewGuid():N}")
        };

        Assert.Equal(PoolReachability.Invalid, _storage.ProbeReachability(pool));
    }
}