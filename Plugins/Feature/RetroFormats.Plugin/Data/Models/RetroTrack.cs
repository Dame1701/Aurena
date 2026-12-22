// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green.
// SPDX-License-Identifier: GPL-3.0-or-later
// ---------------------------------------------------------
// -
using Aurena.Core.Abstractions;
using Aurena.Core.Models;
using Aurena.Core.Platforms;
using Aurena.Core.TypedIds;

namespace RetroFormats.Plugin.Data.Models;

internal sealed class RetroTrack : ITrack, IRatableTrack, ILoudnessCapableTrack, IFileTrack
{

    // The canonical retro source id (stable constant Guid) — the single definition the source and any
    // consumers share.
    public static readonly SourceId Source = (SourceId)new Guid("f347d0d8-7034-46fd-ac2d-4ffb6018df56");
    public RetroTrack(string filePath)
    {
        Id = TrackId.Generate();
        FilePath = filePath;
    }

#pragma warning disable CS8618
    private RetroTrack()
    {
    }
#pragma warning restore CS8618

    public MediaPoolId? MediaPoolId { get; set; }
    public RetroCollectionId? CollectionId { get; set; }
    public DateTime DateAdded { get; set; }
    public string? CustomName { get; set; }

    // The machine this tune targets, determined once at scan from its format (and, for .ay, its replay
    // code). All subsongs of a file share it, so it's denormalised onto each row. Lets search filter by
    // computer — "HydroFool on the Amstrad" resolves to the CPC version rather than the C64 one.
    public ComputerPlatform Platform { get; set; }

    // A pure ZX Spectrum 1-bit *beeper* tune — a .ay file whose replay code only toggles the ULA speaker and
    // never drives the AY chip. Orthogonal to Platform (which stays ZxSpectrum): it distinguishes beeper music
    // from AY music so the UI can badge it "BEEPER" rather than "AY". Determined once at scan (AyMachineDetector),
    // shared by all subsongs of a file, so denormalised onto each row like Platform. Only ever true for .ay.
    public bool IsBeeper { get; set; }

    // The file name (no extension) with HVSC-style underscores shown as spaces. This is the meaningful,
    // searchable label for a subsong — SID subsongs themselves are unnamed, so the file name is the name
    // users actually see (the accent-coloured group header) and search for. Not mapped (get-only).
    public string DisplayFileName => Path.GetFileNameWithoutExtension(FilePath).Replace('_', ' ');

    // A cheap signature of the backing file at the last scan, so a re-scan can recognise an unchanged module
    // and skip re-loading it through the emulator (which is what made a full HVSC re-scan take minutes just to
    // re-read titles and durations). All of a file's subsongs share the file, so both are denormalised onto
    // every row. Stored as UTC ticks rather than DateTime so the value round-trips SQLite's TEXT date storage
    // exactly — sub-tick drift would make every file look changed and defeat the skip. Zero on a legacy row
    // (pre-signature): it never matches a real file, so such a module is re-parsed once and then recognised.
    public long FileModifiedTicks { get; set; }
    public long FileSizeBytes { get; set; }

    // A scanned track's FilePath is relative to this pool's root (RetroScanService sets the pool on every
    // track it creates), so the track has to advertise itself as pool-backed or IMediaPoolService.ResolvePath
    // — which dispatches on IFileTrack — silently hands the relative path straight back. That is what made a
    // retro path unresolvable everywhere except the one place that resolved it by hand.
    //
    // Explicit, and nullable-tolerant: the stored id stays optional for a track that lives outside any pool
    // (an absolute path), and default is exactly what Resolve reads as "no such pool", so such a track comes
    // back untouched rather than being combined with an unrelated root.
    MediaPoolId IFileTrack.MediaPoolId => MediaPoolId ?? default;

    // Hydrated from ILoudnessService; not persisted on the track row (lives in Aud_TrackLoudness).
    // Null = unanalysed.
    public Loudness? Loudness { get; set; }

    // Hydrated from IRatingService; not persisted on the track row (lives in Aud_TrackRating).
    public int Rating { get; set; }

    public TrackId Id { get; init; }

    public SourceId SourceId => Source;
    public string Name { get; set; } = "Unknown";
    public int Index { get; set; }
    public int DiscNumber => 0;
    public TimeSpan Duration { get; set; }
    public string FilePath { get; set; } = string.Empty;
    public int SubsongIndex { get; set; }
}