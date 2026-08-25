// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using System.Collections.Immutable;
using System.Reactive.Disposables;
using AudioTransformation.Plugin.Data.Models;
using AudioTransformation.Plugin.Encoding;
using Aurena.Core;
using Aurena.Core.Abstractions;
using Aurena.Core.Events;
using Aurena.Core.MessageBus;
using Aurena.Core.Models;
using Aurena.Core.TypedIds;
using Aurena.Workflow.Abstractions;
using Avalonia.Threading;
using Microsoft.Extensions.Logging.Abstractions;

namespace AudioTransformation.Plugin.CdRipper;

/// <summary>Design-time only — provides dummy tracks for the Avalonia previewer.</summary>
internal class RipperPluginViewModelDesign : RipperPluginViewModel
{
    public RipperPluginViewModelDesign()
        : base(new NullDiscService(), new NullCdRipSubmissionService(), new NullWorkflowEngine(),
            new NullEncodingProfileService(),
            new NullMediaPoolService(),
            new NullMessageBus(), new CdRipperSettings(), Dispatcher.UIThread,
            NullLogger<RipperPluginViewModel>.Instance)
    {
        DiscTitle = "Nevermind";
        DiscArtist = "Nirvana";
        DiscYearText = "1991";

        Tracks.Add(MakeTrack(1, "Smells Like Teen Spirit", "Nirvana", "5:01"));
        Tracks.Add(MakeTrack(2, "In Bloom", "Nirvana", "4:14"));
        Tracks.Add(MakeTrack(3, "Come as You Are", "Nirvana", "3:39"));
        Tracks.Add(MakeTrack(4, "Breed", "Nirvana", "3:03"));
        Tracks.Add(MakeTrack(5, "Lithium", "Nirvana", "4:17"));
        Tracks.Add(MakeTrack(6, "Polly", "Nirvana", "2:57"));
        Tracks.Add(MakeTrack(7, "Territorial Pissings", "Nirvana", "2:22"));
        Tracks.Add(MakeTrack(8, "Drain You", "Nirvana", "3:43"));
        Tracks.Add(MakeTrack(9, "Lounge Act", "Nirvana", "2:36"));
        Tracks.Add(MakeTrack(10, "Stay Away", "Nirvana", "3:32"));
        Tracks.Add(MakeTrack(11, "On a Plain", "Nirvana", "3:16"));
        Tracks.Add(MakeTrack(12, "Something in the Way", "Nirvana", "3:52"));
    }

    private static DiscTrackViewModel MakeTrack(int number, string title, string artist, string duration)
    {
        var track = new DiscTrack
        {
            Number = number,
            Title = title,
            Artist = artist,
            Duration = TimeSpan.ParseExact(duration, @"m\:ss", null)
        };
        return new DiscTrackViewModel(track, _ => Task.CompletedTask);
    }

    // ── Stub services ────────────────────────────────────────────────────────

    // Disc stub: NullDiscService's "no drives, no disc" behaviour is exactly what the previewer wants,
    // so the designer shares it rather than keeping a second copy.

    private sealed class NullEncodingProfileService : IEncodingProfileService
    {
        public Task<List<EncodingProfileItem>> GetAllAsync()
            => Task.FromResult(new List<EncodingProfileItem>());

        // Design-time only, and GetAllAsync offers no profiles, so nothing can reach this with a real one.
        public string FileExtensionFor(EncodingProfileItem profile)
            => throw new NotSupportedException();

        public string StreamingFileExtensionFor(EncodingProfileItem profile)
            => throw new NotSupportedException();

        public Task<EncodingProfileItem> AddAsync(string name, EncodingFormat format, string data)
            => throw new NotSupportedException();

        public Task UpdateAsync(EncodingProfileItem item)
            => Task.CompletedTask;

        public Task DeleteAsync(Guid id)
            => Task.CompletedTask;
    }

    private sealed class NullMediaPoolService : IMediaPoolService
    {
        public Task<IReadOnlyList<MediaPool>> GetAllAsync()
            => Task.FromResult<IReadOnlyList<MediaPool>>([]);

        public MediaPool? GetById(MediaPoolId id)
            => null;

        public string ResolvePath(ITrack track)
            => track.FilePath;

        public string Resolve(MediaPoolId mediaPoolId, string relativePath)
            => relativePath;

        public string ToRelative(MediaPoolId mediaPoolId, string absolutePath)
            => absolutePath;

        public Task<MediaPool> AddAsync(string name, string rootPath, bool isDefault)
            => throw new NotSupportedException();

        public Task<MediaPool> AddAsync(MediaPool pool)
            => throw new NotSupportedException();

        public Task UpdateAsync(MediaPool pool)
            => Task.CompletedTask;

        public Task SetLastScannedAsync(IReadOnlyCollection<MediaPoolId> ids, DateTime whenUtc)
            => Task.CompletedTask;

        public Task SetRuntimeRootPathAsync(MediaPoolId id, string? rootPath)
            => Task.CompletedTask;

        public Task DeleteAsync(MediaPoolId id)
            => Task.CompletedTask;

        public Task SetDefaultAsync(MediaPoolId id)
            => Task.CompletedTask;
    }

    private sealed class NullMessageBus : IMemoryMessageBus
    {
        public IDisposable Subscribe<T>(Action<T> handler)
            => Disposable.Empty;

        public IDisposable SubscribeAsync<T>(Func<T, Task> handler)
            => Disposable.Empty;

        public void Publish<T>(T domainEvent) where T : class
        {
        }

        public void PublishSync<T>(T domainEvent) where T : class
        {
        }
    }

    // Design-time stub: the previewer never submits a rip.
    private sealed class NullCdRipSubmissionService : ICdRipSubmissionService
    {
        public Task<WorkflowId> SubmitRipAsync(
            Disc disc, IReadOnlyList<DiscTrack> tracks, MediaPool pool, EncodingProfileItem profile,
            string fileExtension, string device) => Task.FromResult(WorkflowId.Generate());
    }

    // Design-time stub: the previewer never runs a workflow, so nothing here has anything to act on.
    private sealed class NullWorkflowEngine : IWorkflowEngine
    {
        public Task<WorkflowId> SubmitAsync(
            WorkflowDefinition definition, CancellationToken cancellationToken = default)
            => Task.FromResult(WorkflowId.Generate());

        public Task CancelAsync(WorkflowId workflowId, CancellationToken cancellationToken = default)
            => Task.CompletedTask;

        public Task<bool> RetryAsync(WorkflowId workflowId, CancellationToken cancellationToken = default)
            => Task.FromResult(false);

        public Task<bool> DeleteAsync(WorkflowId workflowId, CancellationToken cancellationToken = default)
            => Task.FromResult(false);

        public Task<ImmutableArray<WorkflowStatusSnapshot>> GetActiveAsync(
            CancellationToken cancellationToken = default)
            => Task.FromResult(ImmutableArray<WorkflowStatusSnapshot>.Empty);

        public Task<ImmutableArray<FinishedWorkflow>> GetFinishedAsync(
            int limit, CancellationToken cancellationToken = default)
            => Task.FromResult(ImmutableArray<FinishedWorkflow>.Empty);

        public Task<int> TrimFinishedAsync(int keep, CancellationToken cancellationToken = default)
            => Task.FromResult(0);
    }
}