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

// The macOS mounter's command building is the fiddly, hardware-independent part (credential escaping, SMB
// share vs NFS export, argument order). These pin it; the actual mount execution is exercised opt-in against
// a real share.
public sealed class MacShareMounterTests
{
    private static PoolMountDescriptor Smb(string? username, string host = "nas.local", string share = "music")
        => new(MediaPoolId.Generate(), PoolKind.Smb, host, share, username);

    [Fact]
    public void SmbUrl_EmbedsEscapedCredentials()
    {
        // A username and password with URL-significant characters must be escaped so they can't break the URL.
        var url = MacShareMounter.BuildSmbUrl(Smb("home\\dg"), "p@ss:w/rd");

        Assert.Equal("//home%5Cdg:p%40ss%3Aw%2Frd@nas.local/music", url);
    }

    [Fact]
    public void SmbUrl_WithUsernameButNoPassword_OmitsTheColon()
    {
        var url = MacShareMounter.BuildSmbUrl(Smb("damien"), null);

        Assert.Equal("//damien@nas.local/music", url);
    }

    [Fact]
    public void SmbUrl_WithNoUsername_IsAnonymous()
    {
        var url = MacShareMounter.BuildSmbUrl(Smb(username: null), null);

        Assert.Equal("//nas.local/music", url);
    }

    [Fact]
    public void SmbMount_UsesMountSmbfs_WithNoPromptFlag_AndMountPointLast()
    {
        var (file, args) = MacShareMounter.BuildSmbMount(Smb("damien"), "secret", "/mnt/x");

        Assert.Equal("/sbin/mount_smbfs", file);
        Assert.Equal("-N", args[0]);
        Assert.Equal("//damien:secret@nas.local/music", args[1]);
        Assert.Equal("/mnt/x", args[2]);
    }

    [Fact]
    public void NfsMount_TargetsHostColonExport_NormalisingTheLeadingSlash()
    {
        // Export given without a leading slash still produces host:/export.
        var descriptor = new PoolMountDescriptor(MediaPoolId.Generate(), PoolKind.Nfs, "nas.local", "volume1/music", null);

        var (file, args) = MacShareMounter.BuildNfsMount(descriptor, "/mnt/x");

        Assert.Equal("/sbin/mount", file);
        Assert.Equal(["-t", "nfs", "-o", "resvport,nolocks", "nas.local:/volume1/music", "/mnt/x"], args);
    }
}