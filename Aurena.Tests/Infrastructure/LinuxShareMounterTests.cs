// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using Aurena.Core.MediaLibrary;
using Aurena.Core.Models;
using Aurena.Core.TypedIds;
using Aurena.Infrastructure.Data.Services;

namespace Aurena.Tests.Infrastructure;

// The Linux mounter's command building — mount.cifs option string, NFS host:export, argument order — is the
// hardware-independent part; these pin it. Actual mounting needs a real share (opt-in).
public sealed class LinuxShareMounterTests
{
    private static PoolMountDescriptor Smb(string? username, string host = "nas.local", string share = "music")
        => new(MediaPoolId.Generate(), PoolKind.Smb, host, share, username);

    [Fact]
    public void CifsOptions_WithNoUsername_IsGuest()
        => Assert.Equal("guest", LinuxShareMounter.BuildCifsOptions(username: null, password: null));

    [Fact]
    public void CifsOptions_WithCredentials_CarriesUsernameAndPassword()
        => Assert.Equal("username=damien,password=hunter2",
            LinuxShareMounter.BuildCifsOptions("damien", "hunter2"));

    [Fact]
    public void CifsOptions_WithUsernameOnly_OmitsPassword()
        => Assert.Equal("username=damien", LinuxShareMounter.BuildCifsOptions("damien", password: null));

    [Fact]
    public void SmbMount_UsesMountCifs_WithHostShareTargetAndOptions()
    {
        var (file, args) = LinuxShareMounter.BuildSmbMount(Smb("damien"), "hunter2", "/mnt/x");

        Assert.Equal("/bin/mount", file);
        Assert.Equal(["-t", "cifs", "//nas.local/music", "/mnt/x", "-o", "username=damien,password=hunter2"], args);
    }

    [Fact]
    public void NfsMount_TargetsHostColonExport_NormalisingTheLeadingSlash()
    {
        var descriptor = new PoolMountDescriptor(MediaPoolId.Generate(), PoolKind.Nfs, "nas.local", "volume1/music", null);

        var (file, args) = LinuxShareMounter.BuildNfsMount(descriptor, "/mnt/x");

        Assert.Equal("/bin/mount", file);
        Assert.Equal(["-t", "nfs", "nas.local:/volume1/music", "/mnt/x"], args);
    }
}
