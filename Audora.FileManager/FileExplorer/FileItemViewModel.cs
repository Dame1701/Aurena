// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using Audora.UI.Threading;
using Avalonia.Threading;
using ReactiveUI;
using File = TagLib.File;

namespace Audora.FileManager.FileExplorer;

public class FileItemViewModel : ReactiveObject
{
    private readonly IDispatcher _dispatcher;
    private string? _artist;
    private TimeSpan _duration;
    private bool _tagsLoaded;
    private string? _title;

    public FileItemViewModel(string fullPath, IDispatcher dispatcher)
    {
        _dispatcher = dispatcher;
        FullPath = fullPath;
        FileName = Path.GetFileName(fullPath);
        Extension = Path.GetExtension(fullPath).TrimStart('.').ToUpperInvariant();
    }

    public string FullPath { get; }
    public string FileName { get; }
    public string Extension { get; }

    public bool TagsLoaded
    {
        get => _tagsLoaded;
        private set => this.RaiseAndSetIfChanged(ref _tagsLoaded, value);
    }

    public string? Title
    {
        get => _title;
        private set
        {
            this.RaiseAndSetIfChanged(ref _title, value);
            this.RaisePropertyChanged(nameof(DisplayName));
        }
    }

    public string? Artist
    {
        get => _artist;
        private set => this.RaiseAndSetIfChanged(ref _artist, value);
    }

    public TimeSpan Duration
    {
        get => _duration;
        private set
        {
            this.RaiseAndSetIfChanged(ref _duration, value);
            this.RaisePropertyChanged(nameof(HasDuration));
        }
    }

    public string DisplayName => !string.IsNullOrEmpty(Title) ? Title : FileName;
    public bool HasDuration => Duration > TimeSpan.Zero;

    public void RequestTagLoad()
    {
        if (_tagsLoaded)
        {
            return;
        }

        _ = Task.Run(LoadTagsAsync);
    }

    private async Task LoadTagsAsync()
    {
        try
        {
            using var tf = File.Create(FullPath);
            var title = tf.Tag.Title;
            var artist = tf.Tag.FirstAlbumArtist is { Length: > 0 } aa
                ? aa
                : tf.Tag.FirstPerformer;
            var duration = tf.Properties.Duration;

            await _dispatcher.InvokeAsync(() =>
            {
                Title = title;
                Artist = artist;
                Duration = duration;
                TagsLoaded = true;
            });
        }
        catch
        {
            await _dispatcher.InvokeAsync(() => TagsLoaded = true);
        }
    }
}