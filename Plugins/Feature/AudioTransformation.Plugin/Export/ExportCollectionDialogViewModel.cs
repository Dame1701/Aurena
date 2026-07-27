// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Reactive;
using System.Reactive.Linq;
using Aurena.Core;
using Aurena.Core.Abstractions;
using ReactiveUI;
using AudioTransformation.Plugin.Encoding;
using Aurena.UI;

namespace AudioTransformation.Plugin.Export;

/// <summary>
///     Drives the shared export dialog (docs/workflow-engine-plan.md §12.6): pick an encoding profile (or keep
///     the original format), pick a writable destination, and choose whether the files land in a subfolder
///     named after the collection. It gathers the choice and nothing else — building and submitting the
///     workflow belongs to the caller, so one dialog serves albums, playlists and podcasts alike.
/// </summary>
internal sealed class ExportCollectionDialogViewModel : ViewModelBase
{
    private readonly Func<string, bool> _isDirectoryWritable;
    private readonly string _itemNoun;
    private readonly IReadOnlyList<ITrack> _exportableTracks;
    private readonly Func<EncodingProfileItem, string> _fileExtensionFor;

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
        _exportableTracks = exportableTracks;
        _fileExtensionFor = fileExtensionFor;
        TotalItemCount = totalItemCount;
        Profiles = profiles;
        _itemNoun = itemNoun;
        _isDirectoryWritable = isDirectoryWritable ?? FileUtilities.IsDirectoryWritable;
        AllowsKeepOriginalFormat = allowsKeepOriginalFormat;
        BlockingReason = blockingReason;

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
            (destination, profile, keepOriginal, error) =>
                !string.IsNullOrWhiteSpace(destination)
                && error is null
                && (keepOriginal || profile is not null)
                && ExportableItemCount > 0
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

    /// <summary>
    ///     Raised when the user asks to browse. Picking a folder needs a <c>TopLevel</c>, so the view owns the
    ///     platform picker and calls <see cref="ApplyBrowsedPath" /> with what it got — the same split
    ///     <c>RetroSettingsEditorView</c> uses. Null (an unwired view) simply means no browsing, never a crash.
    /// </summary>
    public event Func<Task>? BrowseRequestedAsync;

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

    public int ExportableItemCount => _exportableTracks.Count;

    /// <summary>
    ///     The names the export will actually write, in order — the same rule the submitter applies, so what
    ///     is listed is what lands. Shown in full rather than truncated: seeing every file is what confirms the
    ///     whole collection is going, and an empty list is the loudest possible sign that something is wrong.
    /// </summary>
    public IReadOnlyList<string> PreviewFileNames
    {
        get
        {
            var extension = KeepOriginalFormat || SelectedProfile is null
                ? null
                : _fileExtensionFor(SelectedProfile);

            return _exportableTracks
                .Select((track, index) => FileUtilities.FormatTrackFileName(
                    index + 1,
                    track.Name,
                    extension ?? Path.GetExtension(track.FilePath).TrimStart('.')))
                .ToList();
        }
    }

    public int TotalItemCount { get; }

    public EncodingProfileItem? SelectedProfile
    {
        get;
        set
        {
            this.RaiseAndSetIfChanged(ref field, value);
            this.RaisePropertyChanged(nameof(PreviewFileNames));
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
            this.RaisePropertyChanged(nameof(PreviewFileNames));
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
            var noun = TotalItemCount == 1 ? _itemNoun : _itemNoun + "s";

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

    /// <summary>The choice, once Submit has fired. Only meaningful after the dialog closes via Submit.</summary>
    public ExportCollectionOptions ToOptions() => new(
        DestinationPath,
        KeepOriginalFormat ? null : SelectedProfile?.Id,
        CreateCollectionSubfolder);

    /// <summary>Called by the view with whatever the platform folder picker returned.</summary>
    public void ApplyBrowsedPath(string path) => DestinationPath = path;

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
