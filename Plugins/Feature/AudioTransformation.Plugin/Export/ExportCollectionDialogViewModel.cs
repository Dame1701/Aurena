// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using System.Collections.ObjectModel;
using System.Reactive;
using AudioTransformation.Plugin.Encoding;
using Aurena.Core;
using Aurena.Core.Abstractions;
using Aurena.Core.TypedIds;
using Aurena.UI;
using ReactiveUI;

namespace AudioTransformation.Plugin.Export;

/// <summary>
///     Drives the shared export dialog (docs/workflow-engine-plan.md §12.6): pick an encoding profile (or keep
///     the original format), pick a writable destination, and choose whether the files land in a subfolder
///     named after the collection. It gathers the choice and nothing else — building and submitting the
///     workflow belongs to the caller, so one dialog serves albums, playlists and podcasts alike.
/// </summary>
internal sealed class ExportCollectionDialogViewModel : ViewModelBase
{
    private readonly Func<EncodingProfileItem, string> _fileExtensionFor;
    private readonly Func<string, bool> _isDirectoryWritable;

    /// <param name="collectionName">Names the collection in the prompt and seeds the subfolder preview.</param>
    /// <param name="exportableTracks">
    ///     The items that actually have a file to export, in export order. Fewer than
    ///     <paramref name="totalItemCount" /> for a podcast whose episodes are not all downloaded — the
    ///     difference is stated on screen rather than silently exporting a subset of what the user selected.
    ///     The tracks themselves (not just a count) because the dialog previews the output file names.
    /// </param>
    /// <param name="fileExtensionFor">
    ///     Resolves a profile's output extension. Injected because the format descriptors live in a plugin,
    ///     out of reach from here — and because the answer is not the format's name (AAC produces "m4a").
    /// </param>
    /// <param name="itemNoun">Singular noun for the collection's members — "track", "episode".</param>
    /// <param name="attribution">
    ///     Who the collection belongs to — an album's artist, a podcast's publisher. Shown in the window title
    ///     beside the name, so a dialog floating over the app still says what it is about. Optional because a
    ///     playlist has nobody to credit.
    /// </param>
    /// <param name="isDirectoryWritable">
    ///     Seam for the write probe, so the validation logic is testable without a read-only directory.
    ///     Defaults to the real filesystem probe.
    /// </param>
    /// <param name="allowsKeepOriginalFormat">
    ///     Whether to offer the "keep original format" copy. False for a produced collection (retro), whose
    ///     tunes cannot be copied as-is — the toggle is hidden rather than shown-and-disabled, since a copy is
    ///     not a thing that collection can do at all.
    /// </param>
    /// <param name="blockingReason">
    ///     A reason the export cannot proceed, from the owning plugin (e.g. a retro tune of unknown length), or
    ///     null. When set it is shown and Submit stays disabled — the refusal is named here, before submit,
    ///     rather than faulting the workflow minutes later.
    /// </param>
    public ExportCollectionDialogViewModel(
        string collectionName,
        IReadOnlyList<ITrack> exportableTracks,
        int totalItemCount,
        IReadOnlyList<EncodingProfileItem> profiles,
        Func<EncodingProfileItem, string> fileExtensionFor,
        string itemNoun = "track",
        string? attribution = null,
        Func<string, bool>? isDirectoryWritable = null,
        bool allowsKeepOriginalFormat = true,
        string? blockingReason = null,
        string? initialDestination = null)
    {
        CollectionName = collectionName;
        Attribution = attribution;
        _fileExtensionFor = fileExtensionFor;
        TotalItemCount = totalItemCount;
        Profiles = profiles;
        ItemSummary = itemNoun;
        _isDirectoryWritable = isDirectoryWritable ?? FileUtilities.IsDirectoryWritable;
        AllowsKeepOriginalFormat = allowsKeepOriginalFormat;
        BlockingReason = blockingReason;

        // One row per exportable track, each able to remove itself. Built before the profile is chosen below,
        // since selecting a profile renumbers and re-extensions these rows.
        Files = [.. exportableTracks.Select(track => new ExportFileItemViewModel(track, RemoveFile))];
        ExportableItemCount = Files.Count;

        SelectedProfile = profiles.FirstOrDefault();

        // Pre-fill the last-used destination so a repeat export doesn't re-hunt for the folder. Assigned after
        // _isDirectoryWritable so its validation runs — a remembered folder that has since gone read-only or
        // been unmounted surfaces its error here, with Submit gated, rather than faulting the workflow later.
        if (!string.IsNullOrWhiteSpace(initialDestination))
        {
            DestinationPath = initialDestination;
        }

        // Everything the button depends on, in one place — the destination must be present and writable, a
        // format must be settled one way or the other, there must be something to export, and the owning
        // plugin must not have refused the export outright.
        var canSubmit = this.WhenAnyValue(
            x => x.DestinationPath,
            x => x.SelectedProfile,
            x => x.KeepOriginalFormat,
            x => x.DestinationError,
            x => x.ExportableItemCount,
            (destination, profile, keepOriginal, error, count) =>
                !string.IsNullOrWhiteSpace(destination)
                && error is null
                && (keepOriginal || profile is not null)
                && count > 0
                && blockingReason is null);

        SubmitCommand = ReactiveCommand.Create(() => { }, canSubmit);
        CancelCommand = ReactiveCommand.Create(() => { });
        BrowseCommand = ReactiveCommand.CreateFromTask(async () =>
        {
            if (BrowseRequestedAsync is { } handler)
            {
                await handler();
            }
        });
    }

    public string CollectionName { get; }

    public string? Attribution { get; }

    /// <summary>
    ///     The window's title bar. Names what is being exported rather than just the verb, so the dialog is
    ///     identifiable when it is floating over the app or in a window list.
    /// </summary>
    public string WindowTitle => string.IsNullOrWhiteSpace(Attribution)
        ? $"Export — {CollectionName}"
        : $"Export — {CollectionName} ({Attribution})";

    public IReadOnlyList<EncodingProfileItem> Profiles { get; }

    /// <summary>
    ///     The files the export will write, one row per track, each removable. Editing this list is how the user
    ///     prunes the export at the point of exporting; the surviving rows' track ids are what
    ///     <see cref="RemainingTrackIds" /> hands back to the submitter, so the media and the playlist both
    ///     follow the pruning.
    /// </summary>
    public ObservableCollection<ExportFileItemViewModel> Files { get; }

    /// <summary>
    ///     How many files will be exported right now. A settable reactive property rather than a count off the
    ///     list, because it gates the Submit button and must re-evaluate when a row is removed — down to zero,
    ///     which disables Submit exactly as an all-un-downloaded podcast does.
    /// </summary>
    public int ExportableItemCount
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    /// <summary>
    ///     The output file names in order — the same rule the submitter applies, so what is listed is what lands.
    ///     A projection over <see cref="Files" />, kept for the callers (and tests) that just want the names.
    /// </summary>
    public IReadOnlyList<string> PreviewFileNames => Files.Select(item => item.FileName).ToList();

    /// <summary>
    ///     The surviving rows' track ids, in list order — what the submitter exports. Removing a row drops its id
    ///     here, so both the copied media and the written playlist reflect the pruning.
    /// </summary>
    public IReadOnlyList<TrackId> RemainingTrackIds => Files.Select(item => item.Track.Id).ToList();

    public int TotalItemCount { get; }

    public EncodingProfileItem? SelectedProfile
    {
        get;
        set
        {
            this.RaiseAndSetIfChanged(ref field, value);
            RefreshFileNames();
        }
    }

    /// <summary>
    ///     Copy the files as they are instead of transcoding. Selects the copy path over the encode path when
    ///     the workflow is built, and greys out the profile picker because it no longer means anything.
    /// </summary>
    public bool KeepOriginalFormat
    {
        get;
        set
        {
            this.RaiseAndSetIfChanged(ref field, value);
            this.RaisePropertyChanged(nameof(IsProfileSelectionEnabled));
            RefreshFileNames();
        }
    }

    public bool IsProfileSelectionEnabled => !KeepOriginalFormat;

    /// <summary>
    ///     Whether the "keep original format" copy option is offered. A produced collection (retro) cannot be
    ///     copied as-is, so its toggle is hidden entirely rather than shown disabled.
    /// </summary>
    public bool AllowsKeepOriginalFormat { get; }

    /// <summary>
    ///     Why the export is refused before it starts (e.g. a retro tune of unknown length), or null. Shown in
    ///     the dialog and gates Submit, so the cause is named here rather than faulting the workflow later.
    /// </summary>
    public string? BlockingReason { get; }

    public bool HasBlockingReason => BlockingReason is not null;

    public string DestinationPath
    {
        get;
        set
        {
            this.RaiseAndSetIfChanged(ref field, value);
            ValidateDestination();
            this.RaisePropertyChanged(nameof(DestinationPreview));
        }
    } = string.Empty;

    /// <summary>
    ///     Why the chosen destination cannot be used, or null when it is fine. Shown next to the path and gates
    ///     Submit, so an unwritable folder is refused here rather than faulting a workflow minutes later.
    /// </summary>
    public string? DestinationError
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    }

    public bool CreateCollectionSubfolder
    {
        get;
        set
        {
            this.RaiseAndSetIfChanged(ref field, value);
            this.RaisePropertyChanged(nameof(DestinationPreview));
        }
    } = true;

    /// <summary>
    ///     Whether to also write an <c>.m3u8</c> playlist beside the exported files. On by default: it is the
    ///     portable way to hand the collection to another music player, and it costs a single small text file.
    /// </summary>
    public bool WritePlaylistFile
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    } = true;

    /// <summary>
    ///     Whether to also bundle the export into a single <c>.zip</c> beside the loose files — a convenience for
    ///     handing it over as one file, not a playable format. Off by default: most exports stay a plain folder.
    /// </summary>
    public bool BundleAsZip
    {
        get;
        set => this.RaiseAndSetIfChanged(ref field, value);
    }

    /// <summary>
    ///     Where the files will actually end up, so the subfolder checkbox explains itself instead of the user
    ///     having to picture it. Sanitised exactly as the export will name the folder.
    /// </summary>
    public string DestinationPreview
    {
        get
        {
            if (string.IsNullOrWhiteSpace(DestinationPath))
            {
                return string.Empty;
            }

            return CreateCollectionSubfolder
                ? Path.Combine(DestinationPath, FileUtilities.SanitizeFileName(CollectionName))
                : DestinationPath;
        }
    }

    /// <summary>
    ///     What will be exported, terse enough to sit in the Files section's title. When some items have no
    ///     file the shortfall is named, because exporting 12 of 40 episodes without saying so reads as success
    ///     and is discovered much later.
    /// </summary>
    public string ItemSummary
    {
        get
        {
            var noun = TotalItemCount == 1 ? field : field + "s";

            return ExportableItemCount == TotalItemCount
                ? $"{TotalItemCount} {noun}"
                : $"{ExportableItemCount} of {TotalItemCount} {noun}";
        }
    }

    /// <summary>
    ///     The Files section's heading. The count rides here rather than in a line of its own, now that the
    ///     collection is named in the window title.
    /// </summary>
    public string FilesSectionTitle => $"Files ({ItemSummary})";

    public bool HasNothingToExport => ExportableItemCount == 0;

    public ReactiveCommand<Unit, Unit> SubmitCommand { get; }

    public ReactiveCommand<Unit, Unit> CancelCommand { get; }

    public ReactiveCommand<Unit, Unit> BrowseCommand { get; }

    /// <summary>
    ///     Raised when the user asks to browse. Picking a folder needs a <c>TopLevel</c>, so the view owns the
    ///     platform picker and calls <see cref="ApplyBrowsedPath" /> with what it got — the same split
    ///     <c>RetroSettingsEditorView</c> uses. Null (an unwired view) simply means no browsing, never a crash.
    /// </summary>
    public event Func<Task>? BrowseRequestedAsync;

    /// <summary>The choice, once Submit has fired. Only meaningful after the dialog closes via Submit.</summary>
    public ExportCollectionOptions ToOptions() => new(
        DestinationPath,
        KeepOriginalFormat ? null : SelectedProfile?.Id,
        CreateCollectionSubfolder,
        WritePlaylistFile,
        BundleAsZip);

    /// <summary>Called by the view with whatever the platform folder picker returned.</summary>
    public void ApplyBrowsedPath(string path) => DestinationPath = path;

    // Drops a row the user no longer wants. The count gates Submit and feeds the summary/title/empty-state, and
    // the surviving rows renumber so the preview stays "01, 02, 03…" contiguous — exactly what will be written.
    private void RemoveFile(ExportFileItemViewModel item)
    {
        Files.Remove(item);
        ExportableItemCount = Files.Count;
        RefreshFileNames();

        this.RaisePropertyChanged(nameof(ItemSummary));
        this.RaisePropertyChanged(nameof(FilesSectionTitle));
        this.RaisePropertyChanged(nameof(HasNothingToExport));
        this.RaisePropertyChanged(nameof(RemainingTrackIds));
    }

    // Renumbers and re-extensions every row from its live position and the chosen format — called whenever the
    // format changes or a row is removed. A produced collection keeps original format's copy path uses the
    // track's own extension; a re-encode uses the profile's.
    private void RefreshFileNames()
    {
        var extension = KeepOriginalFormat || SelectedProfile is null
            ? null
            : _fileExtensionFor(SelectedProfile);

        for (var index = 0; index < Files.Count; index++)
        {
            var track = Files[index].Track;
            Files[index].FileName = FileUtilities.FormatTrackFileName(
                index + 1, track.Name, extension ?? Path.GetExtension(track.FilePath).TrimStart('.'));
        }

        this.RaisePropertyChanged(nameof(PreviewFileNames));
    }

    private void ValidateDestination()
    {
        if (string.IsNullOrWhiteSpace(DestinationPath))
        {
            DestinationError = null; // Nothing chosen yet is not an error, it just isn't submittable.
            return;
        }

        DestinationError = _isDirectoryWritable(DestinationPath)
            ? null
            : "That folder cannot be written to. Choose another.";
    }
}