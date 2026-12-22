// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using System.Reactive;
using AudioTransformation.Plugin.Encoding;
using AudioTransformation.Plugin.Export;
using Aurena.Core.Abstractions;
using Aurena.Core.TypedIds;
using ReactiveUI;

namespace AudioTransformation.Plugin.Tests;

// The export dialog's gating (docs/workflow-engine-plan.md §12.6). These assert the command's CanExecute
// rather than the properties behind it: the Export button's enabled state IS the behaviour, and asserting
// only the underlying flags is how a dialog that never enables its button passes a suite of green tests.
public sealed class ExportCollectionDialogViewModelTests
{
    private static readonly EncodingProfileItem Flac =
        new()
        {
            Id = Guid.NewGuid(),
            Name = "FLAC",
            Format = EncodingFormat.Flac
        };

    private static readonly EncodingProfileItem Mp3 =
        new()
        {
            Id = Guid.NewGuid(),
            Name = "MP3 320",
            Format = EncodingFormat.Mp3
        };

    [Fact]
    public void Export_IsRefused_UntilADestinationIsChosen()
    {
        var vm = CreateViewModel();

        Assert.False(CanExecuteNow(vm.SubmitCommand));

        vm.ApplyBrowsedPath("/writable");

        Assert.True(CanExecuteNow(vm.SubmitCommand));
    }

    // The dialog opens on the last-used destination, so a repeat export doesn't re-hunt for the folder — and,
    // being writable, is submittable straight away.
    [Fact]
    public void ARememberedDestination_PrefillsAndIsReadyToSubmit()
    {
        var vm = CreateViewModel(initialDestination: "/writable");

        Assert.Equal("/writable", vm.DestinationPath);
        Assert.True(CanExecuteNow(vm.SubmitCommand));
    }

    // A remembered folder that has since gone (unmounted drive, deleted) still pre-fills, but is refused here
    // with its error shown — not left to fault the workflow later.
    [Fact]
    public void ARememberedDestination_ThatIsNoLongerWritable_IsPrefilledButRefused()
    {
        var vm = CreateViewModel(initialDestination: "/gone", isDirectoryWritable: _ => false);

        Assert.Equal("/gone", vm.DestinationPath);
        Assert.False(CanExecuteNow(vm.SubmitCommand));
        Assert.NotNull(vm.DestinationError);
    }

    // The whole point of probing at submit time: an unwritable destination is refused here, not by a
    // workflow that faults minutes later with the user no longer watching.
    [Fact]
    public void Export_IsRefused_WhenTheDestinationCannotBeWrittenTo()
    {
        var vm = CreateViewModel(isDirectoryWritable: _ => false);

        vm.ApplyBrowsedPath("/read-only");

        Assert.False(CanExecuteNow(vm.SubmitCommand));
        Assert.NotNull(vm.DestinationError);
    }

    // Choosing a good folder after a bad one must clear the refusal, or the dialog is stuck.
    [Fact]
    public void ChoosingAWritableFolder_ClearsAnEarlierDestinationError()
    {
        var vm = CreateViewModel(isDirectoryWritable: path => path == "/writable");

        vm.ApplyBrowsedPath("/read-only");
        Assert.NotNull(vm.DestinationError);

        vm.ApplyBrowsedPath("/writable");

        Assert.Null(vm.DestinationError);
        Assert.True(CanExecuteNow(vm.SubmitCommand));
    }

    // A podcast whose episodes are all un-downloaded has files for none of them. Exporting nothing
    // "successfully" is the failure mode worth blocking.
    [Fact]
    public void Export_IsRefused_WhenNothingHasAFileToExport()
    {
        var vm = CreateViewModel(exportableItemCount: 0, totalItemCount: 40);

        vm.ApplyBrowsedPath("/writable");

        Assert.False(CanExecuteNow(vm.SubmitCommand));
        Assert.True(vm.HasNothingToExport);
    }

    [Fact]
    public void ASubsetWithFiles_IsStatedRatherThanSilentlyExported()
    {
        var vm = CreateViewModel(exportableItemCount: 12, totalItemCount: 40, itemNoun: "episode");

        Assert.Equal("12 of 40 episodes", vm.ItemSummary);
        Assert.Equal("Files (12 of 40 episodes)", vm.FilesSectionTitle);
    }

    [Fact]
    public void EverythingHavingAFile_ReadsAsAPlainCount()
    {
        var vm = CreateViewModel(exportableItemCount: 14, totalItemCount: 14);

        Assert.Equal("14 tracks", vm.ItemSummary);
        Assert.Equal("Files (14 tracks)", vm.FilesSectionTitle);
    }

    // Null ProfileId is what selects the copy path over the encode path when the workflow is built,
    // so it has to survive the round-trip through the dialog's result.
    [Fact]
    public void KeepingTheOriginalFormat_YieldsNoProfileAndDisablesTheProfilePicker()
    {
        var vm = CreateViewModel();
        vm.ApplyBrowsedPath("/writable");

        vm.KeepOriginalFormat = true;

        Assert.False(vm.IsProfileSelectionEnabled);
        Assert.Null(vm.ToOptions().ProfileId);
        Assert.True(CanExecuteNow(vm.SubmitCommand));
    }

    [Fact]
    public void ChoosingAProfile_CarriesItsIdIntoTheResult()
    {
        var vm = CreateViewModel();
        vm.ApplyBrowsedPath("/writable");

        vm.SelectedProfile = Mp3;

        Assert.Equal(Mp3.Id, vm.ToOptions().ProfileId);
    }

    // With no profiles configured and no "keep original" choice there is nothing to encode to.
    [Fact]
    public void Export_IsRefused_WhenThereAreNoProfilesAndTheOriginalIsNotKept()
    {
        var vm = CreateViewModel(profiles: []);
        vm.ApplyBrowsedPath("/writable");

        Assert.False(CanExecuteNow(vm.SubmitCommand));

        vm.KeepOriginalFormat = true;

        Assert.True(CanExecuteNow(vm.SubmitCommand));
    }

    [Fact]
    public void ThePreview_ShowsTheSubfolderAndSanitisesItsName()
    {
        var vm = CreateViewModel(collectionName: "AC/DC: Back in Black");
        vm.ApplyBrowsedPath("/music");

        Assert.Equal(Path.Combine("/music", "AC_DC_ Back in Black"), vm.DestinationPreview);

        vm.CreateCollectionSubfolder = false;

        Assert.Equal("/music", vm.DestinationPreview);
    }

    [Fact]
    public void TheResult_CarriesTheDestinationAndSubfolderChoice()
    {
        var vm = CreateViewModel();
        vm.ApplyBrowsedPath("/writable");
        vm.CreateCollectionSubfolder = false;

        var options = vm.ToOptions();

        Assert.Equal("/writable", options.DestinationRoot);
        Assert.False(options.CreateCollectionSubfolder);
    }

    // Writing a portable .m3u8 is the point of the feature, so the box is ticked by default and rides into the
    // result — a user who wants only the audio can untick it.
    [Fact]
    public void TheResult_AsksForThePlaylistFile_ByDefault()
    {
        var vm = CreateViewModel();
        vm.ApplyBrowsedPath("/writable");

        Assert.True(vm.WritePlaylistFile);
        Assert.True(vm.ToOptions().WritePlaylistFile);

        vm.WritePlaylistFile = false;

        Assert.False(vm.ToOptions().WritePlaylistFile);
    }

    // Bundling is opt-in: the box starts unticked, and only rides into the result once the user asks for it.
    [Fact]
    public void TheResult_DoesNotBundleAsZip_UnlessAsked()
    {
        var vm = CreateViewModel();
        vm.ApplyBrowsedPath("/writable");

        Assert.False(vm.BundleAsZip);
        Assert.False(vm.ToOptions().BundleAsZip);

        vm.BundleAsZip = true;

        Assert.True(vm.ToOptions().BundleAsZip);
    }

    // The title bar names what is being exported, so the dialog is identifiable over the app.
    [Fact]
    public void TheWindowTitle_NamesTheCollectionAndWhoItIsBy()
    {
        var vm = CreateViewModel("Magical Mystery Tour", attribution: "The Beatles");

        Assert.Equal("Export — Magical Mystery Tour (The Beatles)", vm.WindowTitle);
    }

    // A playlist has nobody to credit, so it must not trail an empty pair of brackets.
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void TheWindowTitle_OmitsTheBrackets_WhenThereIsNobodyToCredit(string? attribution)
    {
        var vm = CreateViewModel("Road Trip", attribution: attribution);

        Assert.Equal("Export — Road Trip", vm.WindowTitle);
    }

    // The preview lists every file, numbered by position and carrying the chosen profile's extension — the
    // same rule the submitter applies, so what is listed is what lands.
    [Fact]
    public void ThePreview_ListsEveryOutputFile_WithTheChosenFormatsExtension()
    {
        var vm = CreateViewModel(exportableItemCount: 3);

        vm.SelectedProfile = Flac;

        Assert.Equal(["01 - Track 1.flac", "02 - Track 2.flac", "03 - Track 3.flac"], vm.PreviewFileNames);
    }

    [Fact]
    public void ThePreview_KeepsEachSourcesOwnExtension_WhenNotReEncoding()
    {
        var vm = CreateViewModel(exportableItemCount: 2);

        vm.KeepOriginalFormat = true;

        Assert.Equal(["01 - Track 1.mp3", "02 - Track 2.mp3"], vm.PreviewFileNames);
    }

    // Changing the format has to re-read the list, or the preview quietly describes the previous choice.
    [Fact]
    public void ThePreview_FollowsTheFormatChoice()
    {
        var vm = CreateViewModel(exportableItemCount: 1);

        vm.SelectedProfile = Flac;
        Assert.Equal(["01 - Track 1.flac"], vm.PreviewFileNames);

        vm.SelectedProfile = Mp3;
        Assert.Equal(["01 - Track 1.mp3"], vm.PreviewFileNames);

        vm.KeepOriginalFormat = true;
        Assert.Equal(["01 - Track 1.mp3"], vm.PreviewFileNames);
    }

    // Nothing exportable means an empty list, which is exactly the signal that something is wrong — this is
    // the state that shipped invisibly when the album grid handed over a track-less summary.
    [Fact]
    public void ThePreview_IsEmpty_WhenThereIsNothingToExport()
    {
        var vm = CreateViewModel(exportableItemCount: 0, totalItemCount: 12);

        Assert.Empty(vm.PreviewFileNames);
    }

    // A produced collection (retro) hides "keep original format" entirely — a copy cannot express a subsong,
    // so the option is not shown-and-disabled but simply absent. The default profile still makes it submittable.
    [Fact]
    public void WhenTheOwnerForbidsKeepingTheOriginal_TheToggleIsHidden()
    {
        var vm = CreateViewModel(allowsKeepOriginalFormat: false);
        vm.ApplyBrowsedPath("/writable");

        Assert.False(vm.AllowsKeepOriginalFormat);
        Assert.False(vm.KeepOriginalFormat);
        Assert.True(CanExecuteNow(vm.SubmitCommand));
    }

    // A blocking reason (a retro tune of unknown length) is named here and refuses Submit, rather than
    // faulting the workflow minutes later — even with a good destination and a profile chosen.
    [Fact]
    public void ABlockingReason_IsShown_AndRefusesExport()
    {
        var vm = CreateViewModel(blockingReason: "3 tunes have no known length — check the HVSC path.");
        vm.ApplyBrowsedPath("/writable");
        vm.SelectedProfile = Flac;

        Assert.True(vm.HasBlockingReason);
        Assert.Equal("3 tunes have no known length — check the HVSC path.", vm.BlockingReason);
        Assert.False(CanExecuteNow(vm.SubmitCommand));
    }

    // Pruning a row at the dialog drops it from the preview, and the survivors renumber so the list stays
    // "01, 02, 03…" contiguous — exactly what will be written.
    [Fact]
    public void RemovingAFile_DropsItFromThePreview_AndRenumbersTheRest()
    {
        var vm = CreateViewModel(exportableItemCount: 3);
        vm.SelectedProfile = Flac;

        vm.Files[1].RemoveCommand.Execute().Subscribe(); // drop "Track 2"

        Assert.Equal(["01 - Track 1.flac", "02 - Track 3.flac"], vm.PreviewFileNames);
    }

    // The surviving rows' ids are what the submitter exports, so a removed row must fall out of them — this is
    // what makes both the copied media and the written playlist follow the pruning.
    [Fact]
    public void RemovingAFile_NarrowsTheTrackIdsHandedBack()
    {
        var first = new FakeTrack("First", "/library/a.mp3");
        var second = new FakeTrack("Second", "/library/b.mp3");
        var vm = CreateViewModel(exportableTracks: [first, second]);

        vm.Files[0].RemoveCommand.Execute().Subscribe();

        Assert.Equal([second.Id], vm.RemainingTrackIds);
    }

    // Removing the last row is the same dead-end as an all-un-downloaded podcast: nothing to export, Submit off.
    [Fact]
    public void RemovingEveryFile_DisablesExport()
    {
        var vm = CreateViewModel(exportableItemCount: 1, totalItemCount: 1);
        vm.ApplyBrowsedPath("/writable");
        Assert.True(CanExecuteNow(vm.SubmitCommand));

        vm.Files[0].RemoveCommand.Execute().Subscribe();

        Assert.True(vm.HasNothingToExport);
        Assert.False(CanExecuteNow(vm.SubmitCommand));
        Assert.Equal("Files (0 of 1 track)", vm.FilesSectionTitle);
    }

    private static ExportCollectionDialogViewModel CreateViewModel(
        string collectionName = "Rumours",
        int exportableItemCount = 11,
        int totalItemCount = 11,
        IReadOnlyList<EncodingProfileItem>? profiles = null,
        string itemNoun = "track",
        string? attribution = null,
        Func<string, bool>? isDirectoryWritable = null,
        IReadOnlyList<ITrack>? exportableTracks = null,
        bool allowsKeepOriginalFormat = true,
        string? blockingReason = null,
        string? initialDestination = null) =>
        new(collectionName,
            exportableTracks ?? TracksNamed(exportableItemCount),
            totalItemCount,
            profiles ?? [Flac, Mp3],
            profile => profile.Format == EncodingFormat.Aac ? "m4a" : profile.Format.ToString().ToLowerInvariant(),
            itemNoun,
            attribution,
            isDirectoryWritable ?? (_ => true),
            allowsKeepOriginalFormat,
            blockingReason,
            initialDestination);

    private static IReadOnlyList<ITrack> TracksNamed(int count) =>
        [.. Enumerable.Range(1, count).Select(i => (ITrack)new FakeTrack($"Track {i}", $"/library/track{i}.mp3"))];

    // Reads a command's current CanExecute synchronously — it replays the latest value on subscribe.
    private static bool CanExecuteNow(ReactiveCommand<Unit, Unit> command)
    {
        var canExecute = false;
        using var subscription = command.CanExecute.Subscribe(value => canExecute = value);
        return canExecute;
    }

    private sealed record FakeTrack(string Name, string FilePath) : ITrack
    {
        public TrackId Id { get; } = TrackId.Generate();
        public SourceId SourceId => default;
        public int Index => 1;
        public int DiscNumber => 1;
        public TimeSpan Duration => TimeSpan.FromMinutes(3);
        public int SubsongIndex => 0;
    }
}