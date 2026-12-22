// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Reactive;
using System.Reactive.Linq;
using System.Windows.Input;
using Aurena.Core;
using Aurena.Core.MediaLibrary;
using Aurena.Core.Models;
using Aurena.Core.Security;
using Aurena.Core.TypedIds;
using Aurena.Extensibility;
using Aurena.UI.Editors;
using NSubstitute;
using ReactiveUI;

namespace Aurena.Tests.UI;

// The media-pool editor offers a type selector (Local Folder / SMB / NFS). Selecting a kind swaps the settings
// body; saving a network pool persists its descriptor and stashes the password in the secret store. These pin
// the swap and the save wiring.
public sealed class MediaPoolsEditorViewModelTests
{
    private readonly IMediaPoolService _mediaPool = Substitute.For<IMediaPoolService>();
    private readonly IShareMounter _mounter = Substitute.For<IShareMounter>();
    private readonly ISecretStore _secretStore = Substitute.For<ISecretStore>();

    private MediaPoolsEditorViewModel CreateEditor(params IPoolContentContributor[] contributors)
    {
        _mediaPool.GetAllAsync().Returns([]);
        return new MediaPoolsEditorViewModel(_mediaPool, _mounter, _secretStore, contributors);
    }

    [Fact]
    public void StartsOnLocalFolder_WithTheLocalSettingsBody()
    {
        var editor = CreateEditor();

        Assert.Equal(PoolKind.LocalFolder, editor.SelectedKind);
        Assert.IsType<LocalPoolSettingsViewModel>(editor.CurrentSettings);
    }

    [Fact]
    public void SelectingANetworkKind_SwapsToTheMatchingBody_ThenBackToTheSameLocalBody()
    {
        var editor = CreateEditor();
        var localBody = editor.CurrentSettings;

        editor.SelectedKind = PoolKind.Smb;
        Assert.IsType<SmbPoolSettingsViewModel>(editor.CurrentSettings);

        editor.SelectedKind = PoolKind.Nfs;
        Assert.IsType<NfsPoolSettingsViewModel>(editor.CurrentSettings);

        // Returning to local restores the very same body instance, so a typed path survives a round-trip.
        editor.SelectedKind = PoolKind.LocalFolder;
        Assert.Same(localBody, editor.CurrentSettings);
    }

    [Fact]
    public void TogglingAKindItem_DrivesSelectedKind_AndSyncsTheStrip()
    {
        var editor = CreateEditor();
        var nfsItem = editor.KindItems.Single(i => i.Kind == PoolKind.Nfs);

        nfsItem.IsSelected = true;

        Assert.Equal(PoolKind.Nfs, editor.SelectedKind);
        Assert.IsType<NfsPoolSettingsViewModel>(editor.CurrentSettings);
        Assert.Single(editor.KindItems, i => i.IsSelected);
        Assert.True(nfsItem.IsSelected);
    }

    [Fact]
    public async Task SavingANewSmbPool_PersistsTheDescriptor_AndStoresThePasswordUnderThePoolKey()
    {
        var editor = CreateEditor();
        await editor.InitialiseAsync();

        // Add a draft (starts local), switch it to SMB, fill the form.
        await InvokeAsync(editor.AddCommand);
        editor.EditName = "NAS";
        editor.SelectedKind = PoolKind.Smb;
        var smb = Assert.IsType<SmbPoolSettingsViewModel>(editor.CurrentSettings);
        smb.Host = "nas.local";
        smb.ShareOrExport = "music";
        smb.Username = "damien";
        smb.Password = "hunter2";

        MediaPool? added = null;
        _mediaPool.AddAsync(Arg.Do<MediaPool>(p => added = p)).Returns(ci => ci.Arg<MediaPool>());

        await InvokeAsync(editor.SaveCommand);

        // The persisted pool carries the descriptor (never the password), and the password went to the store
        // under the pool's own key.
        Assert.NotNull(added);
        Assert.Equal(PoolKind.Smb, added!.Kind);
        Assert.Equal("nas.local", added.Host);
        Assert.Equal("music", added.ShareOrExport);
        Assert.Equal("damien", added.Username);
        Assert.Equal(string.Empty, added.RootPath);
        _secretStore.Received(1).Set(PoolSecretKeys.Password(added.Id), "hunter2");
    }

    [Fact]
    public async Task SaveIsDisabled_ForAnIncompleteNetworkPool_AndEnabledOnceComplete()
    {
        var editor = CreateEditor();
        await editor.InitialiseAsync();

        await InvokeAsync(editor.AddCommand);
        editor.EditName = "NAS";
        editor.SelectedKind = PoolKind.Smb;
        var smb = Assert.IsType<SmbPoolSettingsViewModel>(editor.CurrentSettings);

        // Host+share missing → cannot save.
        Assert.False(editor.SaveCommand.CanExecute(null));

        smb.Host = "nas.local";
        smb.ShareOrExport = "music";

        Assert.True(editor.SaveCommand.CanExecute(null));
    }

    [Fact]
    public async Task DeletingAPool_TotalsEveryContributorsTrackCount_IntoTheConfirmation()
    {
        // The delete confirmation must tell the user what a hard cascade will remove, summed across every
        // library slice that holds content in the pool — so a delete is never a silent library wipe.
        var target = new MediaPool
        {
            Id = MediaPoolId.Generate(),
            Name = "Retro",
            RootPath = "/retro"
        };
        var other = new MediaPool
        {
            Id = MediaPoolId.Generate(),
            Name = "Albums",
            RootPath = "/albums"
        };

        var albums = Substitute.For<IPoolContentContributor>();
        albums.CountTracksInPoolAsync(target.Id).Returns(40);
        var retro = Substitute.For<IPoolContentContributor>();
        retro.CountTracksInPoolAsync(target.Id).Returns(2);

        var editor = CreateEditor(albums, retro);
        _mediaPool.GetAllAsync().Returns([target, other]); // after CreateEditor, which resets the stub to empty
        await editor.InitialiseAsync();
        editor.SelectedPool = editor.Pools.Single(p => p.Id == target.Id);

        string? shownMessage = null;
        editor.ConfirmDeleteRequested = message =>
        {
            shownMessage = message;
            return Task.FromResult(false); // decline, so the test asserts the prompt, not the delete
        };

        await InvokeAsync(editor.DeleteCommand);

        Assert.NotNull(shownMessage);
        Assert.Contains("42", shownMessage);
        Assert.Contains("Retro", shownMessage);
        await _mediaPool.DidNotReceive().DeleteAsync(Arg.Any<MediaPoolId>());
    }

    // The editor's commands are ReactiveCommand<Unit, Unit>; awaiting Execute() runs the async body to
    // completion deterministically (no polling).
    private static async Task InvokeAsync(ICommand command)
        => await ((ReactiveCommand<Unit, Unit>)command).Execute();
}