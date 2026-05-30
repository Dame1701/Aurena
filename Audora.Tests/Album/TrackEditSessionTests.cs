using System.Collections.ObjectModel;
using System.ComponentModel;
using Album.Plugin.Data.Models;
using Album.Plugin.Tracks;

namespace Audora.Tests.Album;

public class TrackEditSessionTests
{
    private static TrackViewModel Track(string name, int index = 1, int disc = 1, string path = "/pool/song.flac") =>
        new(new AlbumTrack(path) { Name = name, Index = index, DiscNumber = disc });

    private static (TrackEditSession Session, ObservableCollection<TrackViewModel> Tracks) NewSession(
        params TrackViewModel[] tracks)
    {
        var collection = new ObservableCollection<TrackViewModel>(tracks);
        return (new TrackEditSession(collection), collection);
    }

    private static TrackEditSession ActiveSession(params TrackViewModel[] tracks)
    {
        var (session, _) = NewSession(tracks);
        session.EditCollectionName = "Album";
        session.EditCollectionArtist = "Artist";
        session.EditCollectionYear = "2000";
        session.CaptureOriginals("Album", "Artist", "2000");
        session.IsActive = true;
        session.SubscribeAll();
        return session;
    }

    [Fact]
    public void HasUnsavedChanges_FalseWhenNotActive()
    {
        var session = ActiveSession(Track("a"));
        session.IsActive = false;

        session.EditCollectionName = "Changed";

        Assert.False(session.HasUnsavedChanges);
    }

    [Fact]
    public void HasUnsavedChanges_FalseWhenMatchingSnapshot()
    {
        var session = ActiveSession(Track("a"));

        Assert.False(session.HasUnsavedChanges);
    }

    [Fact]
    public void HasUnsavedChanges_TrueWhenHeaderFieldChanged()
    {
        var session = ActiveSession(Track("a"));

        session.EditCollectionName = "Different";

        Assert.True(session.HasUnsavedChanges);
    }

    [Fact]
    public void HasUnsavedChanges_TrueWhenTrackCountDiffersFromSnapshot()
    {
        var (session, tracks) = NewSession(Track("a"));
        session.CaptureOriginals(string.Empty, string.Empty, string.Empty);
        session.IsActive = true;

        tracks.Add(Track("b"));

        Assert.True(session.HasUnsavedChanges);
    }

    [Fact]
    public void HasUnsavedChanges_TrueWhenTrackEditNameChanged()
    {
        var track = Track("a");
        var session = ActiveSession(track);

        track.EditName = "renamed";

        Assert.True(session.HasUnsavedChanges);
    }

    [Fact]
    public void HasUnsavedChanges_TrueWhenFolderSyncPending()
    {
        var session = ActiveSession(Track("a"));

        session.FolderSyncPending = true;

        Assert.True(session.HasUnsavedChanges);
    }

    [Fact]
    public void HasUnsavedChanges_TrueWhenProposedAlbumSidecarSet()
    {
        var session = ActiveSession(Track("a"));

        session.ProposedAlbumSidecar = new AlbumSidecar { ReleaseName = "X" };

        Assert.True(session.HasUnsavedChanges);
    }

    [Fact]
    public void HasAlbumSidecarChanges_FalseWhenNoProposedSidecar()
    {
        var session = ActiveSession(Track("a"));

        Assert.False(session.HasAlbumSidecarChanges);
    }

    [Fact]
    public void HasAlbumSidecarChanges_TrueWhenProposedAndNoOriginal()
    {
        var session = ActiveSession(Track("a"));

        session.ProposedAlbumSidecar = new AlbumSidecar { ReleaseName = "X" };

        Assert.True(session.HasAlbumSidecarChanges);
    }

    [Fact]
    public void HasAlbumSidecarChanges_FalseWhenProposedEqualsOriginal()
    {
        var session = ActiveSession(Track("a"));
        var original = new AlbumSidecar { ReleaseName = "X", Genres = ["rock"] };
        session.OriginalAlbumSidecar = original;

        session.ProposedAlbumSidecar = original.Clone();

        Assert.False(session.HasAlbumSidecarChanges);
    }

    [Fact]
    public void HasAlbumSidecarChanges_TrueWhenProposedDiffersFromOriginal()
    {
        var session = ActiveSession(Track("a"));
        session.OriginalAlbumSidecar = new AlbumSidecar { ReleaseName = "X" };

        session.ProposedAlbumSidecar = new AlbumSidecar { ReleaseName = "Y" };

        Assert.True(session.HasAlbumSidecarChanges);
    }

    [Fact]
    public void HasPendingSidecarChanges_TrueWhenTrackHasSidecarChanges()
    {
        var track = Track("a");
        track.OriginalSidecar = new TrackSidecar { Title = "a" };
        track.ProposedSidecar = new TrackSidecar { Title = "b" };
        var session = ActiveSession(track);

        Assert.True(session.HasPendingSidecarChanges);
    }

    [Fact]
    public void EditCollectionNameSetter_RaisesHasUnsavedChanges()
    {
        var session = ActiveSession(Track("a"));
        var raised = false;
        ((INotifyPropertyChanged)session).PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(TrackEditSession.HasUnsavedChanges))
            {
                raised = true;
            }
        };

        session.EditCollectionName = "New";

        Assert.True(raised);
    }

    [Fact]
    public void SubscribeAll_TrackEditNameChange_UpdatesProposedSidecarTitle()
    {
        var track = Track("a");
        track.OriginalSidecar = new TrackSidecar { Title = "a", TrackNumber = 1 };
        var session = ActiveSession(track);

        track.EditName = "renamed";

        Assert.NotNull(track.ProposedSidecar);
        Assert.Equal("renamed", track.ProposedSidecar!.Title);
    }

    [Fact]
    public void EditCollectionNameSetter_SyncsToProposedAlbumSidecar()
    {
        var session = ActiveSession(Track("a"));
        session.OriginalAlbumSidecar = new AlbumSidecar { ReleaseName = "Album", ArtistName = "Artist" };
        session.ProposedAlbumSidecar = session.OriginalAlbumSidecar.Clone();

        session.EditCollectionName = "Renamed Album";

        Assert.Equal("Renamed Album", session.ProposedAlbumSidecar!.ReleaseName);
    }

    [Fact]
    public void ResetSubscriptions_StopsTrackEditsFromAffectingDirtyState()
    {
        var track = Track("a");
        var session = ActiveSession(track);
        session.ResetSubscriptions();

        track.EditName = "renamed";

        // The snapshot still reflects the original name, so the comparison is dirty,
        // but no ProposedSidecar was produced because the subscription was torn down.
        Assert.Null(track.ProposedSidecar);
    }

    [Fact]
    public void RaiseDirtyChanged_RaisesHasUnsavedChanges()
    {
        var session = ActiveSession(Track("a"));
        var raised = false;
        ((INotifyPropertyChanged)session).PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(TrackEditSession.HasUnsavedChanges))
            {
                raised = true;
            }
        };

        session.RaiseDirtyChanged();

        Assert.True(raised);
    }
}
