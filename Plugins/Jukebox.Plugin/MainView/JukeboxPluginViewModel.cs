// --------------------------------------------------------------
//  Copyright (c) 2025-2026 Damien C Green. All rights reserved.
// --------------------------------------------------------------

using System.Collections.ObjectModel;
using System.Reactive;
using Audora.Core.Events;
using Audora.Core.Jukebox;
using Audora.Core.MessageBus;
using Audora.UI;
using Avalonia.Media;
using Avalonia.Threading;
using Jukebox.Plugin.Assets;
using Jukebox.Plugin.Services;
using Material.Icons;
using ReactiveUI;

namespace Jukebox.Plugin.MainView;

public class JukeboxPluginViewModel : MediaPluginViewModel
{
    private readonly IDispatcher _dispatcher;
    private readonly IJukeboxService _jukebox;

    public JukeboxPluginViewModel(IMemoryMessageBus messageBus, IDispatcher dispatcher, IJukeboxService jukebox)
    {
        _dispatcher = dispatcher;
        _jukebox = jukebox;
        _ = messageBus.SubscribeAsync<JukeboxQueueChangedEvent>(OnQueueChangedAsync);

        TakeOverCommand = ReactiveCommand.Create(
            () => _jukebox.TakeOver(),
            this.WhenAnyValue(x => x.CanTakeOver));
    }

    public override MaterialIconKind Icon => MaterialIconKind.QueueMusic;
    public override Geometry? CustomIconGeometry => JukeboxIconGeometry.Instance;
    public override string FriendlyName => "Jukebox";
    public override string PluginName => "Jukebox";
    public override bool SupportsSearch => false;

    public JukeboxEntry? NowPlaying
    {
        get;
        private set
        {
            this.RaiseAndSetIfChanged(ref field, value);
            this.RaisePropertyChanged(nameof(CanTakeOver));
        }
    }

    public ObservableCollection<JukeboxEntry> QueueEntries { get; } = [];

    public bool IsActive
    {
        get;
        private set
        {
            this.RaiseAndSetIfChanged(ref field, value);
            this.RaisePropertyChanged(nameof(CanTakeOver));
        }
    }

    public bool CanTakeOver => !IsActive && (NowPlaying is not null || QueueEntries.Count > 0);

    public ReactiveCommand<Unit, Unit> TakeOverCommand { get; }

    public string StatusText
    {
        get;
        private set => this.RaiseAndSetIfChanged(ref field, value);
    } = "Jukebox is idle";

    public override void PerformSearch(string searchTerms)
    {
    }

    protected override void ScanForMedia()
    {
    }

    protected override void SortByAlbum()
    {
    }

    protected override void SortByArtist()
    {
    }

    protected override void SortByYear()
    {
    }

    protected override void SortByDateAdded()
    {
    }

    private Task OnQueueChangedAsync(JukeboxQueueChangedEvent e)
    {
        _dispatcher.Post(() =>
        {
            IsActive = e.State.IsActive;
            NowPlaying = e.State.NowPlaying;

            QueueEntries.Clear();
            foreach (var entry in e.State.Queue)
            {
                QueueEntries.Add(entry);
            }

            this.RaisePropertyChanged(nameof(CanTakeOver));

            var total = e.State.Queue.Length + (e.State.NowPlaying is not null ? 1 : 0);
            StatusText = total switch
            {
                0 => "Jukebox is idle",
                1 => "1 track in queue",
                _ => $"{total} tracks in queue"
            };
        });
        return Task.CompletedTask;
    }
}