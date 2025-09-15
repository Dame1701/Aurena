using System.Windows.Input;
using ReactiveUI;

namespace Podcast.Plugin.ViewModels;

public class PodcastViewModel : ReactiveObject
{
    public ICommand PodcastSelectedCommand { get; }

    public PodcastViewModel()
    {
        PodcastSelectedCommand = ReactiveCommand.Create(PodcastSelected);
    }
    
    private void PodcastSelected()
    {
    }
}