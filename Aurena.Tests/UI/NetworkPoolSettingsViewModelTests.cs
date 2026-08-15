// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using System.Reactive.Linq;
using Aurena.Core.MediaLibrary;
using Aurena.Core.Models;
using Aurena.Core.Security;
using Aurena.Core.TypedIds;
using Aurena.UI.Editors;
using NSubstitute;

namespace Aurena.Tests.UI;

// The SMB/NFS settings bodies validate their required fields (gating Save) and drive Test-connection through
// the mounter — mounting to prove the connection, then unmounting since Test is a check, not an activation.
public sealed class NetworkPoolSettingsViewModelTests
{
    private readonly IShareMounter _mounter = Substitute.For<IShareMounter>();
    private readonly ISecretStore _secretStore = Substitute.For<ISecretStore>();

    private SmbPoolSettingsViewModel Smb() => new(_mounter, _secretStore);

    [Fact]
    public void IsComplete_RequiresHostAndShare()
    {
        var smb = Smb();
        Assert.False(smb.IsComplete);

        smb.Host = "nas.local";
        Assert.False(smb.IsComplete);

        smb.ShareOrExport = "music";
        Assert.True(smb.IsComplete);
    }

    [Fact]
    public async Task TestConnection_Success_StashesPassword_MountsThenUnmounts_AndReports()
    {
        var smb = Smb();
        smb.PoolId = MediaPoolId.Generate();
        smb.Host = "nas.local";
        smb.ShareOrExport = "music";
        smb.Username = "damien";
        smb.Password = "hunter2";
        _mounter.MountAsync(Arg.Any<PoolMountDescriptor>(), Arg.Any<CancellationToken>())
            .Returns(MountResult.Mounted("/Volumes/test"));

        await smb.TestConnectionCommand.Execute();

        // The typed password is stashed under the pool key (so the mounter can read it), the share is mounted
        // to prove it, then unmounted (Test leaves nothing attached), and success is reported.
        _secretStore.Received(1).Set(PoolSecretKeys.Password(smb.PoolId), "hunter2");
        await _mounter.Received(1).UnmountAsync("/Volumes/test", Arg.Any<CancellationToken>());
        Assert.False(smb.TestStatusIsError);
        Assert.Contains("success", smb.TestStatus, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task TestConnection_Failure_ReportsTheError_AndUnmountsNothing()
    {
        var smb = Smb();
        smb.PoolId = MediaPoolId.Generate();
        smb.Host = "nas.local";
        smb.ShareOrExport = "music";
        _mounter.MountAsync(Arg.Any<PoolMountDescriptor>(), Arg.Any<CancellationToken>())
            .Returns(MountResult.Failed("authentication failed"));

        await smb.TestConnectionCommand.Execute();

        Assert.True(smb.TestStatusIsError);
        Assert.Equal("authentication failed", smb.TestStatus);
        await _mounter.DidNotReceive().UnmountAsync(Arg.Any<string>(), Arg.Any<CancellationToken>());
    }
}
