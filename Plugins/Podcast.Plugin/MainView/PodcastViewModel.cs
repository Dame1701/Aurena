using System.Windows.Input;
using ReactiveUI;

namespace Podcast.Plugin;

public class PodcastViewModel : ReactiveObject
{
    public PodcastViewModel()
    {
        PodcastSelectedCommand = ReactiveCommand.Create(PodcastSelected);
    }

    public ICommand PodcastSelectedCommand { get; }

    private void PodcastSelected()
    {
    }
}