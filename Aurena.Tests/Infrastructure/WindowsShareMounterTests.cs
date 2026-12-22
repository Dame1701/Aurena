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

// The Windows mounter's command building — the UNC path, net use argument order, NFS drive mapping, and the
// UNC-vs-drive unmount split — is the hardware-independent part; these pin it.
public sealed class WindowsShareMounterTests
{
    private static PoolMountDescriptor Smb(string? username, string host = "nas.local", string share = "music")
        => new(MediaPoolId.Generate(), PoolKind.Smb, host, share, username);

    [Fact]
    public void UncPath_JoinsHostAndShare()
        => Assert.Equal(@"\\nas.local\music", WindowsShareMounter.UncPath(Smb(username: null)));

    [Fact]
    public void SmbConnect_WithCredentials_PutsPasswordThenUser()
    {
        var (file, args) = WindowsShareMounter.BuildSmbConnect(Smb("damien"), "hunter2");

        Assert.Equal("net", file);
        Assert.Equal(["use", @"\\nas.local\music", "hunter2", "/user:damien"], args);
    }

    [Fact]
    public void SmbConnect_GuestConnection_HasNoCredentialArgs()
    {
        var (_, args) = WindowsShareMounter.BuildSmbConnect(Smb(username: null), null);

        Assert.Equal(["use", @"\\nas.local\music"], args);
    }

    [Fact]
    public void SmbConnect_UsernameOnly_OmitsThePassword()
    {
        var (_, args) = WindowsShareMounter.BuildSmbConnect(Smb("damien"), null);

        Assert.Equal(["use", @"\\nas.local\music", "/user:damien"], args);
    }

    [Fact]
    public void SmbDisconnect_DeletesTheUncConnection()
    {
        var (file, args) = WindowsShareMounter.BuildSmbDisconnect(@"\\nas.local\music");

        Assert.Equal("net", file);
        Assert.Equal(["use", @"\\nas.local\music", "/delete", "/y"], args);
    }

    [Fact]
    public void NfsMount_MapsHostExportToTheDriveLetter()
    {
        var descriptor = new PoolMountDescriptor(MediaPoolId.Generate(), PoolKind.Nfs, "nas.local", "volume1/music", null);

        var (file, args) = WindowsShareMounter.BuildNfsMount(descriptor, 'Z');

        Assert.Equal("mount", file);
        Assert.Equal(["-o", "anon", "nas.local:/volume1/music", "Z:"], args);
    }

    [Fact]
    public void NfsUnmount_TargetsTheDrive_WithoutTrailingSlash()
    {
        var (file, args) = WindowsShareMounter.BuildNfsUnmount(@"Z:\");

        Assert.Equal("umount", file);
        Assert.Equal(["Z:"], args);
    }
}