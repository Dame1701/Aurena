// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Albums.Plugin.Albums;
using Albums.Plugin.MediaScan;
using Albums.Plugin.Metadata;
using Albums.Plugin.Tracks;
using Aurena.Core;
using Aurena.Core.MessageBus;
using Aurena.Testing;
using Aurena.Workflow.Abstractions;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;


namespace Albums.Plugin.Tests;

// Leaving edit mode with unsaved changes asks through IEditorDialogs, so both answers can be driven headless.
public sealed class AlbumMetadataEditorViewModelTests
{
    private readonly IEditorDialogs _dialogs = EditorWorkflowTestDoubles.Dialogs();
    private readonly IAlbumEditorHost _host = EditorWorkflowTestDoubles.Host();

    private AlbumMetadataEditorViewModel CreateEditorWithUnsavedChanges()
    {
        var mediaPool = Substitute.For<IMediaPoolService>();
        var trackIdentifier = Substitute.For<ITrackIdentifier>();
        var albumEditStore = Substitute.For<IAlbumEditStore>();
        var fingerprintCoordinator = Substitute.For<ITrackFingerprintCoordinator>();
        var stateLoader = new EditorStateLoader(mediaPool, Substitute.For<ISidecarService>(), fingerprintCoordinator);
        var editor = new AlbumMetadataEditorViewModel(
            _host,
            (h, s) => new TrackFingerprintViewModel(
                h, s, new ImmediateDispatcher(), mediaPool, fingerprintCoordinator, trackIdentifier, _dialogs,
                NullLogger<TrackFingerprintViewModel>.Instance),
            (h, s) => new AlbumPersistenceViewModel(
                h, s, albumEditStore, _dialogs,
                new AlbumSaveCommand(
                    _dialogs, stateLoader, Substitute.For<IAlbumSaveCoordinator>(),
                    Substitute.For<IAudioPlayService>(), new AlbumRelocationPlanner(mediaPool),
                    Substitute.For<IAlbumRelocationSubmitter>()),
                new WriteTagsCommand(_dialogs, Substitute.For<IWorkflowEngine>()),
                new SyncFilenamesCommand(
                    _dialogs, mediaPool, Substitute.For<IAlbumFolderSyncService>(),
                    Substitute.For<IAudioPlayService>(), albumEditStore, Substitute.For<IMemoryMessageBus>())),
            _dialogs,
            stateLoader);
        editor.EditSession.IsActive = true;
        editor.EditSession.EditCollectionName = "Edited";
        return editor;
    }

    [Fact]
    public void ExitEdit_UnsavedChangesAndUserStays_StaysInEditMode()
    {
        // Arrange
        var editor = CreateEditorWithUnsavedChanges();
        _dialogs.ConfirmLeaveAsync().Returns(false);

        // Act
        editor.ExitEditCommand.Execute(null);

        // Assert
        _host.DidNotReceive().RefreshAfterEditEnds();
    }

    [Fact]
    public void ExitEdit_UnsavedChangesAndUserLeaves_ExitsEditMode()
    {
        // Arrange
        var editor = CreateEditorWithUnsavedChanges();
        _dialogs.ConfirmLeaveAsync().Returns(true);

        // Act
        editor.ExitEditCommand.Execute(null);

        // Assert
        _host.Received(1).RefreshAfterEditEnds();
    }
}
