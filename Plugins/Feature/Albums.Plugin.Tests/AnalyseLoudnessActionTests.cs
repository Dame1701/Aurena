// ---------------------------------------------------------
// Copyright (c) 2026 Damien C Green. All rights reserved.
// ---------------------------------------------------------
// -
using Albums.Plugin.Data.Models;
using Albums.Plugin.Data.Repository;
using Albums.Plugin.LoudnessAnalysis;
using Albums.Plugin.Tracks;
using Aurena.Core;
using Aurena.Core.TypedIds;
using Aurena.Workflow.Abstractions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using NSubstitute;
using AlbumEntity = Albums.Plugin.Data.Models.Album;
using AlbumTrack = Albums.Plugin.Data.Models.AlbumTrack;

namespace Albums.Plugin.Tests;

// Step 5d + 7 (origin): the per-album "Analyse loudness" action builds a deep-analysis workflow for the
// album — the whole album as one group (so its album gain combines every track), resolving each file to an
// absolute path under its pool. Resume-aware: an album already fully deep-analysed is skipped.
public sealed class AnalyseLoudnessActionTests
{
    // Reproduces the pre-resume "measure everything" behaviour for the path/grouping assertions.
    private static bool AllNeedDeep(TrackId _) => true;

    private static AlbumEntity AlbumWith(params (string RelativePath, double Seconds)[] tracks)
    {
        var album = new AlbumEntity("An Album", "An Artist", 2000)
        {
            DirectoryPath = "An Artist/An Album"
        };
        foreach (var (path, seconds) in tracks)
        {
            album.Tracks.Add(new AlbumTrack(path)
            {
                Name = Path.GetFileNameWithoutExtension(path),
                Duration = TimeSpan.FromSeconds(seconds)
            });
        }

        return album;
    }

    // Execute() launches RunAsync fire-and-forget from a synchronous context-menu invocation, so a fault in it
    // (here: the repository lookup throws) must be logged rather than vanishing as an unobserved-task exception.
    [Fact]
    public async Task Execute_WhenTheWorkFaults_LogsTheFaultInsteadOfSwallowingIt()
    {
        var repo = Substitute.For<IAlbumRepository>();
        repo.GetAlbumByIdAsync(Arg.Any<AlbumId>())
            .Returns(Task.FromException<AlbumEntity?>(new InvalidOperationException("lookup blew up")));
        var logger = new RecordingLogger<AnalyseLoudnessAction>();
        var action = new AnalyseLoudnessAction(
            ScopeFactoryReturning(repo),
            Substitute.For<IMediaPoolService>(),
            Substitute.For<IWorkflowEngine>(),
            Substitute.For<ILoudnessService>(),
            logger);

        action.Execute(new AlbumContextInfo(AlbumId.Generate(), "An Album", "An Artist", "path", null));

        var entry = await WaitForErrorAsync(logger);
        Assert.IsType<InvalidOperationException>(entry.Exception);
    }

    private static IServiceScopeFactory ScopeFactoryReturning(IAlbumRepository repo)
    {
        var provider = Substitute.For<IServiceProvider>();
        provider.GetService(typeof(IAlbumRepository)).Returns(repo);
        var scope = Substitute.For<IServiceScope>();
        scope.ServiceProvider.Returns(provider);
        var factory = Substitute.For<IServiceScopeFactory>();
        factory.CreateScope().Returns(scope);
        return factory;
    }

    private static async Task<(LogLevel Level, Exception? Exception)> WaitForErrorAsync(RecordingLogger<AnalyseLoudnessAction> logger)
    {
        // Fire-and-forget: give the wrapped continuation a moment to observe and record the fault.
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(2);
        while (DateTime.UtcNow < deadline)
        {
            if (logger.Entries.FirstOrDefault(e => e.Level == LogLevel.Error) is { Exception: not null } hit)
            {
                return hit;
            }

            await Task.Delay(10);
        }

        return Assert.Single(logger.Entries, e => e.Level == LogLevel.Error);
    }

    [Fact]
    public void BuildParameters_makes_one_group_of_every_track_with_absolute_paths()
    {
        var album = AlbumWith(
            ("An Artist/An Album/01.flac", 200),
            ("An Artist/An Album/02.flac", 240));

        var parameters = AnalyseLoudnessAction.BuildParameters(album, "/music", AllNeedDeep);

        Assert.NotNull(parameters);
        var group = Assert.Single(parameters.Groups);
        Assert.Equal(AlbumFacetMapper.Source, group.SourceId);
        Assert.Equal(2, group.Tracks.Length);
        Assert.Equal("/music/An Artist/An Album/01.flac", group.Tracks[0].FilePath);
        Assert.Equal(TimeSpan.FromSeconds(200), group.Tracks[0].Duration);
        Assert.Equal("/music/An Artist/An Album/02.flac", group.Tracks[1].FilePath);
        // The track ids are carried from the album so the store keys line up with the badge.
        Assert.Equal(album.Tracks.Select(t => t.Id), group.Tracks.Select(t => t.TrackId));
    }

    [Fact]
    public void BuildParameters_returns_null_for_an_album_with_no_tracks()
    {
        Assert.Null(AnalyseLoudnessAction.BuildParameters(AlbumWith(), "/music", AllNeedDeep));
    }

    [Fact]
    public void BuildParameters_leaves_paths_as_is_when_there_is_no_pool_root()
    {
        var album = AlbumWith(("/abs/01.flac", 100));

        var parameters = AnalyseLoudnessAction.BuildParameters(album, null, AllNeedDeep);

        Assert.NotNull(parameters);
        Assert.Equal("/abs/01.flac", parameters.Groups[0].Tracks[0].FilePath);
    }

    [Fact]
    public void BuildParameters_returns_null_when_the_whole_album_is_already_deep_analysed()
    {
        var album = AlbumWith(
            ("An Artist/An Album/01.flac", 200),
            ("An Artist/An Album/02.flac", 240));

        // Nothing needs deep analysis — the album is skipped so a re-run resumes rather than restarts.
        Assert.Null(AnalyseLoudnessAction.BuildParameters(album, "/music", _ => false));
    }

    [Fact]
    public void BuildParameters_includes_the_whole_album_when_any_track_still_needs_analysis()
    {
        var album = AlbumWith(
            ("An Artist/An Album/01.flac", 200),
            ("An Artist/An Album/02.flac", 240));
        var firstTrackId = album.Tracks[0].Id;

        // Only one track needs it, but album gain needs every track — so the whole album is measured.
        var parameters = AnalyseLoudnessAction.BuildParameters(album, "/music", id => id == firstTrackId);

        Assert.NotNull(parameters);
        Assert.Equal(2, Assert.Single(parameters.Groups).Tracks.Length);
    }

    private sealed class RecordingLogger<T> : ILogger<T>
    {
        public List<(LogLevel Level, Exception? Exception)> Entries { get; } = [];

        public IDisposable BeginScope<TState>(TState state) where TState : notnull => NullScope.Instance;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter)
            => Entries.Add((logLevel, exception));

        private sealed class NullScope : IDisposable
        {
            public static readonly NullScope Instance = new();

            public void Dispose()
            {
            }
        }
    }
}