// --------------------------------------------------------------
//  Copyright (c) 2025 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Reactive.Disposables;
using AudioTransformation.Plugin.CdRipper.Settings;
using AudioTransformation.Plugin.Data.Models;
using Aurena.Core;
using Aurena.Core.Abstractions;
using Aurena.Core.MessageBus;
using Aurena.Core.Models;
using Aurena.Core.TypedIds;
using Aurena.UI;
using Avalonia.Threading;

namespace AudioTransformation.Plugin.CdRipper;

/// <summary>Design-time only — provides dummy tracks for the Avalonia previewer.</summary>
internal class RipperPluginViewModelDesign : RipperPluginViewModel
{
    public RipperPluginViewModelDesign()
        : base(new NullDiscService(), new NullEncodingProfileService(), new NullMediaPoolService(),
            new NullMessageBus(), new CdRipperSettings(), [], Dispatcher.UIThread)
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

    private sealed class NullDiscService : IDiscService
    {
        public Task<Disc?> LoadDiscAsync(string device, CancellationToken cancellationToken = default)
        {
            return Task.FromResult<Disc?>(null);
        }

        public Task RipTrackAsync(DiscTrack track, string device, string outputPath,
            EncodingProfileItem encodingProfile, IProgress<double> progress,
            CancellationToken cancellationToken = default)
        {
            return Task.CompletedTask;
        }

        public Task PlayTrackAsync(DiscTrack track, string device, CancellationToken cancellationToken = default)
        {
            return Task.CompletedTask;
        }

        public Task StopPlaybackAsync()
        {
            return Task.CompletedTask;
        }

        public Task EjectAsync(string device)
        {
            return Task.CompletedTask;
        }

        public Task<IReadOnlyList<CdDriveInfo>> GetAvailableDrivesAsync()
        {
            return Task.FromResult<IReadOnlyList<CdDriveInfo>>([]);
        }
    }

    private sealed class NullEncodingProfileService : IEncodingProfileService
    {
        public Task<List<EncodingProfileItem>> GetAllAsync()
        {
            return Task.FromResult(new List<EncodingProfileItem>());
        }

        public Task<EncodingProfileItem> AddAsync(string name, EncodingFormat format, string data)
        {
            throw new NotSupportedException();
        }

        public Task UpdateAsync(EncodingProfileItem item)
        {
            return Task.CompletedTask;
        }

        public Task DeleteAsync(Guid id)
        {
            return Task.CompletedTask;
        }
    }

    private sealed class NullMediaPoolService : IMediaPoolService
    {
        public Task<IReadOnlyList<MediaPool>> GetAllAsync()
        {
            return Task.FromResult<IReadOnlyList<MediaPool>>([]);
        }

        public MediaPool? GetById(MediaPoolId id)
        {
            return null;
        }

        public string ResolvePath(ITrack track)
        {
            return track.FilePath;
        }

        public string Resolve(MediaPoolId mediaPoolId, string relativePath)
        {
            return relativePath;
        }

        public string ToRelative(MediaPoolId mediaPoolId, string absolutePath)
        {
            return absolutePath;
        }

        public Task<MediaPool> AddAsync(string name, string rootPath, bool isDefault)
        {
            throw new NotSupportedException();
        }

        public Task UpdateAsync(MediaPool pool)
        {
            return Task.CompletedTask;
        }

        public Task DeleteAsync(MediaPoolId id)
        {
            return Task.CompletedTask;
        }

        public Task SetDefaultAsync(MediaPoolId id)
        {
            return Task.CompletedTask;
        }
    }

    private sealed class NullMessageBus : IMemoryMessageBus
    {
        public IDisposable Subscribe<T>(Action<T> handler)
        {
            return Disposable.Empty;
        }

        public IDisposable SubscribeAsync<T>(Func<T, Task> handler)
        {
            return Disposable.Empty;
        }

        public void Publish<T>(T domainEvent) where T : class
        {
        }

        public void PublishSync<T>(T domainEvent) where T : class
        {
        }
    }
}