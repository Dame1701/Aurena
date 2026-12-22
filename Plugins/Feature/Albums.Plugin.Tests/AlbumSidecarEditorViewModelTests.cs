// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Reactive;
using System.Reactive.Linq;
using Albums.Plugin.Metadata;
using Albums.Plugin.Tracks;
using NSubstitute;
using ReactiveUI;

namespace Albums.Plugin.Tests;

// The album sidecar editor's back button guards unsaved edits through the editor-dialogs port, so the
// guard runs headless: a substituted dialog answers, no window opens.
public sealed class AlbumSidecarEditorViewModelTests
{
    private readonly IEditorDialogs _dialogs = Substitute.For<IEditorDialogs>();
    private int _navigatedBack;

    private AlbumSidecarEditorViewModel CreateEditor()
        => new(
            new AlbumSidecar
            {
                ReleaseName = "Before"
            },
            null,
            _ =>
            {
            },
            () => _navigatedBack++,
            _dialogs);

    private static async Task GoBackAsync(AlbumSidecarEditorViewModel editor)
        => await ((ReactiveCommand<Unit, Unit>)editor.BackCommand).Execute();

    [Fact]
    public async Task Back_WithoutEdits_LeavesWithoutAsking()
    {
        // Arrange
        var editor = CreateEditor();

        // Act
        await GoBackAsync(editor);

        // Assert
        Assert.Equal(1, _navigatedBack);
        await _dialogs.DidNotReceive().ConfirmLeaveAsync();
    }

    [Fact]
    public async Task Back_WithEditsTheUserWantsToKeep_StaysOnTheEditor()
    {
        // Arrange
        var editor = CreateEditor();
        editor.Fields[0].ProposedValue = "After";
        _dialogs.ConfirmLeaveAsync().Returns(false);

        // Act
        await GoBackAsync(editor);

        // Assert
        Assert.Equal(0, _navigatedBack);
    }

    [Fact]
    public async Task Back_WithEditsTheUserDiscards_Leaves()
    {
        // Arrange
        var editor = CreateEditor();
        editor.Fields[0].ProposedValue = "After";
        _dialogs.ConfirmLeaveAsync().Returns(true);

        // Act
        await GoBackAsync(editor);

        // Assert
        Assert.Equal(1, _navigatedBack);
    }
}
