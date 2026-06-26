import {ChangeDetectionStrategy, Component, computed, inject, input, signal} from '@angular/core';
import {MatIconModule} from '@angular/material/icon';
import {ApiService} from '../../../core/services/api.service';
import {RemoteSearchResult} from '../../../core/models/models';

@Component({
  selector: 'app-search-result-item',
  standalone: true,
  imports: [MatIconModule],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './search-result-item.component.html',
  styleUrl: './search-result-item.component.css'
})
export class SearchResultItemComponent {
  result = input.required<RemoteSearchResult>();
  protected artworkError = signal(false);
  private api = inject(ApiService);

  protected artworkUrl = computed(() => {
    const id = this.result().collectionId;
    return id ? this.api.artworkUrl(id) : null;
  });

  protected icon = () => {
    switch (this.result().type) {
      case 'album':
        return 'album';
      case 'playlist':
        return 'queue_music';
      case 'retrocollection':
      case 'retrotrack':
        return 'memory';
      case 'podcast':
        return 'podcasts';
      default:
        return 'music_note';
    }
  };

  // The type pill: collapse the wire types into short, human labels.
  protected typeLabel = () => {
    switch (this.result().type) {
      case 'retrocollection':
        return 'retro';
      case 'retrotrack':
        return 'retro track';
      default:
        return this.result().type;
    }
  };
}
